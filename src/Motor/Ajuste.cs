using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Win32;

namespace Sato_fps
{
    public enum Estado { Disponivel, Ativo, JaEstava, NaoSeAplica }

    // Valor de antes de uma mudanca. Fica no originais.json ate o ajuste ser desfeito.
    public class Original
    {
        public string Ajuste { get; set; }
        public string Titulo { get; set; }
        public string Tipo { get; set; }        // reg, servico, plano, bcd, efeito, hz, cs2, ini, discord
        public string Alvo { get; set; }
        public string Descricao { get; set; }
        public bool Existia { get; set; }
        public string Valor { get; set; }
        public string TipoValor { get; set; }
        public List<string> ChavesCriadas { get; set; }
        public string Extra { get; set; }
        public string Quando { get; set; }
        public long Ordem { get; set; }
        public bool PedeReinicio { get; set; }

        public string Chave() { return Tipo + ":" + Alvo; }
    }

    // Uma mudanca pequena e reversivel (um valor do registro, um servico, um efeito...)
    public abstract class Op
    {
        public abstract string Tipo { get; }
        public abstract string Alvo { get; }
        public string Chave { get { return Tipo + ":" + Alvo; } }
        public abstract string Descricao { get; }
        public virtual bool PorUsuario { get { return false; } }
        public abstract bool NoAlvo();
        public abstract Original Captura();
        public abstract void Aplica(Original original);

        protected Original Novo()
        {
            var o = new Original();
            o.Tipo = Tipo; o.Alvo = Alvo; o.Descricao = Descricao;
            return o;
        }
    }

    public class Situacao
    {
        public Estado Estado;
        public string Motivo;
        public bool TemBackup;
        public bool Reiniciar;
    }

    public class Resultado
    {
        public bool Ok;
        public string Mensagem;
        public long Bytes;          // limpeza: quanto liberou
        public bool Reiniciar;
        public static Resultado Sucesso(string m) { var r = new Resultado(); r.Ok = true; r.Mensagem = m; return r; }
        public static Resultado Falha(string m) { var r = new Resultado(); r.Ok = false; r.Mensagem = m; return r; }
    }

    public class Ajuste
    {
        public string Id;
        public string Titulo;
        public string Descricao;
        public string Nota;
        public string Icone = "\uE713";
        public string Secao;
        public string[] Efeitos = new string[0];
        public string Prova;
        public bool PedeReinicio;
        public string Confirmar;               // pergunta antes de aplicar (null = nao pergunta)
        public string Aviso;                   // linha curta nas listas onde se aplicam varios de uma vez
        public Func<string> NaoSeAplica;       // motivo, ou null se serve para este PC
        public Func<List<Op>> CriaOps;
        public Action DepoisDeMudar;

        public List<Op> Ops() { return CriaOps == null ? new List<Op>() : CriaOps(); }

        public bool MexeNoUsuario()
        {
            try { if (Ops().Any(o => o.PorUsuario)) return true; } catch { }
            return Backup.Do(Id).Any(o => o.Alvo.StartsWith("HKCU|") || o.Tipo == "efeito" || o.Tipo == "ini" || o.Tipo == "discord");
        }

        public Situacao Le()
        {
            var s = new Situacao();
            try
            {
                s.TemBackup = Backup.Tem(Id);
                string motivo = NaoSeAplica == null ? null : NaoSeAplica();
                if (motivo != null && !s.TemBackup) { s.Estado = Estado.NaoSeAplica; s.Motivo = motivo; return s; }
                List<Op> ops = Ops();
                bool noAlvo = ops.Count > 0 && ops.All(o => o.NoAlvo());
                s.Estado = noAlvo ? (s.TemBackup ? Estado.Ativo : Estado.JaEstava) : Estado.Disponivel;
                s.Reiniciar = Backup.ReinicioPendente(Id);
            }
            catch (Exception e)
            {
                s.Estado = Estado.NaoSeAplica;
                s.Motivo = "não deu para ler: " + Sistema.Explica(e);
            }
            return s;
        }

        public Resultado Aplicar()
        {
            string motivo = NaoSeAplica == null ? null : NaoSeAplica();
            if (motivo != null) return Resultado.Falha(Titulo + ": não se aplica a este PC (" + motivo + ").");
            string bloqueio = Sistema.Bloqueio(this);
            if (bloqueio != null) return Resultado.Falha(bloqueio);

            List<Op> ops = Ops();
            var erros = new List<string>();
            lock (Backup.Trava)
            {
                // 1) guarda os originais antes de mexer em qualquer coisa
                foreach (Op op in ops)
                {
                    if (Backup.Busca(Id, op.Chave) != null) continue;   // ja guardado: nao sobrescreve
                    Original o = op.Captura();
                    o.Ajuste = Id; o.Titulo = Titulo; o.PedeReinicio = PedeReinicio;
                    Backup.Guarda(o);
                }
                Backup.Salva();

                // 2) aplica
                foreach (Op op in ops)
                {
                    try { op.Aplica(Backup.Busca(Id, op.Chave)); }
                    catch (Exception e) { erros.Add(op.Descricao + ": " + Sistema.Explica(e)); }
                }
                if (PedeReinicio) Backup.MarcaReinicio(Id, Titulo);
                Backup.Salva();
            }
            Depois();

            // 3) confere
            if (erros.Count == 0)
                foreach (Op op in ops)
                    if (!op.NoAlvo()) erros.Add(op.Descricao + ": o Windows não aceitou a mudança");

            Log.Escreve("aplicar", Id, erros.Count == 0 ? "ok" : string.Join(" | ", erros));
            if (erros.Count > 0) return Resultado.Falha(Titulo + ": " + string.Join("; ", erros));
            var r = Resultado.Sucesso(Titulo + ": aplicado." + (PedeReinicio ? " Reinicie o PC para valer." : ""));
            r.Reiniciar = PedeReinicio;
            return r;
        }

        public Resultado Desfazer()
        {
            string bloqueio = Sistema.Bloqueio(this);
            if (bloqueio != null) return Resultado.Falha(bloqueio);
            List<Original> lista = Backup.Do(Id);
            if (lista.Count == 0) return Resultado.Falha(Titulo + ": o app não mudou nada aqui.");
            var erros = new List<string>();
            lock (Backup.Trava)
            {
                foreach (Original o in lista)
                {
                    try { Restaurador.Restaura(o); Backup.Remove(o); }
                    catch (Exception e) { erros.Add(o.Descricao + ": " + Sistema.Explica(e)); }
                }
                if (PedeReinicio) Backup.MarcaReinicio(Id, Titulo);
                Backup.Salva();
            }
            Depois();
            Log.Escreve("desfazer", Id, erros.Count == 0 ? "ok" : string.Join(" | ", erros));
            if (erros.Count > 0) return Resultado.Falha(Titulo + ": " + string.Join("; ", erros));
            var r = Resultado.Sucesso(Titulo + ": voltou ao original." + (PedeReinicio ? " Reinicie o PC para valer." : ""));
            r.Reiniciar = PedeReinicio;
            return r;
        }

        void Depois()
        {
            if (DepoisDeMudar == null) return;
            try { DepoisDeMudar(); } catch (Exception e) { Log.Escreve("depois", Id, Sistema.Explica(e)); }
        }

        // Volta tudo o que o app mudou, do mais recente para o mais antigo
        public static Resultado DesfazerTudo(Func<string, Ajuste> busca)
        {
            if (!Sistema.Simulado && !Sistema.EhAdmin) return Resultado.Falha("Abra o Sato_fps como administrador para desfazer.");
            var erros = new List<string>();
            var mexidos = new List<string>();
            int total = 0;
            lock (Backup.Trava)
            {
                foreach (Original o in Backup.Todos().OrderByDescending(x => x.Ordem))
                {
                    if (Sistema.UsuarioDiferente != null && (o.Alvo.StartsWith("HKCU|") || o.Tipo == "efeito" || o.Tipo == "ini" || o.Tipo == "discord"))
                    {
                        erros.Add(o.Descricao + ": " + Sistema.UsuarioDiferente);
                        continue;
                    }
                    try
                    {
                        Restaurador.Restaura(o);
                        Backup.Remove(o);
                        total++;
                        if (!mexidos.Contains(o.Ajuste)) mexidos.Add(o.Ajuste);
                        if (o.PedeReinicio) Backup.MarcaReinicio(o.Ajuste, o.Titulo);
                    }
                    catch (Exception e) { erros.Add(o.Descricao + ": " + Sistema.Explica(e)); }
                }
                Backup.Salva();
            }
            foreach (string id in mexidos)
            {
                Ajuste a = busca == null ? null : busca(id);
                if (a != null) a.Depois();
            }
            Sistema.AvisaMudancas();
            Log.Escreve("desfazer-tudo", "*", erros.Count == 0 ? "ok (" + total + ")" : string.Join(" | ", erros));
            if (erros.Count > 0)
                return Resultado.Falha("Voltaram " + total + " itens. Não voltaram: " + string.Join("; ", erros));
            return Resultado.Sucesso(total == 0 ? "Não havia nada para desfazer." : "Tudo voltou ao original (" + total + " itens).");
        }
    }

    // Desfaz a partir do que ficou guardado, sem depender do catalogo
    public static class Restaurador
    {
        public static void Restaura(Original o)
        {
            switch (o.Tipo)
            {
                case "reg": OpRegistro.Restaura(o); break;
                case "atalho": OpAtalho.Restaura(o); break;
                case "servico": OpServico.Restaura(o); break;
                case "plano": OpPlano.Restaura(o); break;
                case "bcd": OpBcd.Restaura(o); break;
                case "efeito": OpEfeito.Restaura(o); break;
                case "hz": OpHz.Restaura(o); break;
                case "cs2": OpCs2.Restaura(o); break;
                case "ini": OpIni.Restaura(o); break;
                case "discord": OpDiscord.Restaura(o); break;
                case "hibernacao": OpHibernacao.Restaura(o); break;
                default: throw new InvalidOperationException("tipo desconhecido no backup: " + o.Tipo);
            }
        }
    }

    // ---- registro ---------------------------------------------------------------
    public class OpRegistro : Op
    {
        public Raiz Raiz;
        public string Caminho;
        public string Nome;
        public object Valor;
        public RegistryValueKind TipoValor;
        public object PadraoSeAusente;      // como o Windows se comporta quando o valor nao existe
        public string Rotulo;               // descricao amigavel (opcional)

        public OpRegistro(Raiz raiz, string caminho, string nome, object valor, RegistryValueKind tipo, object padrao)
        {
            Raiz = raiz; Caminho = caminho; Nome = nome; Valor = valor; TipoValor = tipo; PadraoSeAusente = padrao;
        }

        public static OpRegistro Dword(Raiz r, string caminho, string nome, long valor, long? padrao)
        {
            return new OpRegistro(r, caminho, nome, unchecked((int)valor), RegistryValueKind.DWord,
                                  padrao.HasValue ? (object)unchecked((int)padrao.Value) : null);
        }

        public static OpRegistro Texto(Raiz r, string caminho, string nome, string valor, string padrao)
        {
            return new OpRegistro(r, caminho, nome, valor, RegistryValueKind.String, padrao);
        }

        public override string Tipo { get { return "reg"; } }
        public override string Alvo { get { return Raiz + "|" + Caminho + "|" + Nome; } }
        public override string Descricao { get { return Rotulo ?? Nome + " = " + Mostra(Valor); } }
        public override bool PorUsuario { get { return Raiz == Raiz.HKCU; } }

        protected object Atual()
        {
            object v = Registro.Le(Raiz, Caminho, Nome);
            return v ?? PadraoSeAusente;
        }

        public override bool NoAlvo()
        {
            object atual = Atual();
            return atual != null && Registro.Igual(atual, Valor);
        }

        public override Original Captura()
        {
            Original o = Novo();
            object dado; RegistryValueKind tipo;
            if (Registro.Le(Raiz, Caminho, Nome, out dado, out tipo))
            {
                o.Existia = true;
                o.Valor = Registro.ParaTexto(dado, tipo);
                o.TipoValor = tipo.ToString();
            }
            else o.ChavesCriadas = Registro.ChavesQueFaltam(Raiz, Caminho);
            return o;
        }

        public override void Aplica(Original original) { Registro.Grava(Raiz, Caminho, Nome, Valor, TipoValor); }

        public static void Restaura(Original o)
        {
            string[] p = o.Alvo.Split(new[] { '|' }, 3);
            Raiz r = (Raiz)Enum.Parse(typeof(Raiz), p[0]);
            if (o.Existia)
            {
                var tipo = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), o.TipoValor);
                Registro.Grava(r, p[1], p[2], Registro.DeTexto(o.Valor, tipo), tipo);
            }
            else
            {
                Registro.Apaga(r, p[1], p[2]);
                if (o.ChavesCriadas != null)
                    for (int i = o.ChavesCriadas.Count - 1; i >= 0; i--) Registro.ApagaChaveSeVazia(r, o.ChavesCriadas[i]);
            }
        }

        public static string Mostra(object v)
        {
            if (v is int) { uint u = unchecked((uint)(int)v); return u > 9999 ? "0x" + u.ToString("X") : u.ToString(CultureInfo.InvariantCulture); }
            if (v is byte[]) return BitConverter.ToString((byte[])v).Replace("-", " ");
            return v == null ? "(nada)" : "\"" + v + "\"";
        }
    }

    // DirectXUserGlobalSettings, ou o caminho de um jogo: "Chave=Valor;Chave2=Valor2;". Mexe so na chave do ajuste.
    public class OpDirectX : OpRegistro
    {
        public string Item, ItemValor;

        public OpDirectX(string item, string valor) : this("DirectXUserGlobalSettings", item, valor) { }

        public OpDirectX(string nome, string item, string valor)
            : base(Raiz.HKCU, @"Software\Microsoft\DirectX\UserGpuPreferences", nome, null, RegistryValueKind.String, null)
        {
            Item = item; ItemValor = valor;
        }

        public override string Descricao { get { return Nome.Substring(Nome.LastIndexOf('\\') + 1) + ": " + Item + "=" + ItemValor; } }

        public static List<KeyValuePair<string, string>> Separa(string texto)
        {
            var lista = new List<KeyValuePair<string, string>>();
            foreach (string parte in (texto ?? "").Split(';'))
            {
                if (parte.Trim().Length == 0) continue;
                int i = parte.IndexOf('=');
                lista.Add(i < 0 ? new KeyValuePair<string, string>(parte.Trim(), "")
                                : new KeyValuePair<string, string>(parte.Substring(0, i).Trim(), parte.Substring(i + 1).Trim()));
            }
            return lista;
        }

        public static string Junta(string texto, string item, string valor)
        {
            var lista = Separa(texto);
            bool achou = false;
            for (int i = 0; i < lista.Count; i++)
                if (string.Equals(lista[i].Key, item, StringComparison.OrdinalIgnoreCase))
                {
                    lista[i] = new KeyValuePair<string, string>(lista[i].Key, valor); achou = true;
                }
            if (!achou) lista.Add(new KeyValuePair<string, string>(item, valor));
            return string.Concat(lista.Select(kv => kv.Key + "=" + kv.Value + ";"));
        }

        public override bool NoAlvo()
        {
            string atual = Registro.LeTexto(Raiz, Caminho, Nome);
            return Separa(atual).Any(kv => string.Equals(kv.Key, Item, StringComparison.OrdinalIgnoreCase) && kv.Value == ItemValor);
        }

        public override void Aplica(Original original)
        {
            string atual = Registro.LeTexto(Raiz, Caminho, Nome);
            Registro.Grava(Raiz, Caminho, Nome, Junta(atual, Item, ItemValor), RegistryValueKind.String);
        }
    }

    // Atalho de um recurso de acessibilidade do teclado (o "Flags" dele): tira so o bit do atalho
    // e deixa os outros como a pessoa escolheu.
    public class OpAtalho : Op
    {
        public const int Ligado = 1, Atalho = 4;      // iguais em STICKYKEYS, FILTERKEYS e TOGGLEKEYS
        public string Recurso, Gesto;
        public int Padrao;                            // o que o Windows usa quando o valor nao existe

        public OpAtalho(string recurso, int padrao, string gesto) { Recurso = recurso; Padrao = padrao; Gesto = gesto; }

        string Caminho { get { return @"Control Panel\Accessibility\" + Recurso; } }
        public override string Tipo { get { return "atalho"; } }
        public override string Alvo { get { return "HKCU|" + Caminho + "|Flags"; } }
        public override string Descricao { get { return Recurso + ": sem o atalho (" + Gesto + ")"; } }
        public override bool PorUsuario { get { return true; } }

        public int Flags() { int v; return int.TryParse(Registro.LeTexto(Raiz.HKCU, Caminho, "Flags"), out v) ? v : Padrao; }

        public override bool NoAlvo() { return (Flags() & Atalho) == 0; }

        static string Texto(int v) { return v.ToString(CultureInfo.InvariantCulture); }

        public override Original Captura()
        {
            Original o = OpRegistro.Texto(Raiz.HKCU, Caminho, "Flags", "", null).Captura();
            o.Tipo = Tipo; o.Descricao = Descricao;
            o.Extra = Texto(Flags() & ~Atalho);       // o que o app vai gravar
            return o;
        }

        public override void Aplica(Original original)
        {
            Registro.Grava(Raiz.HKCU, Caminho, "Flags", Texto(Flags() & ~Atalho), RegistryValueKind.String);
        }

        public static void Restaura(Original o)
        {
            string[] p = o.Alvo.Split(new[] { '|' }, 3);
            string atual = Registro.LeTexto(Raiz.HKCU, p[1], p[2]);
            int agora, antes;
            // a pessoa mudou outra opcao do recurso (ou ligou ele) depois: devolve so o atalho
            if (atual != o.Extra && int.TryParse(atual, out agora))
            {
                bool tinha = !int.TryParse(o.Valor, out antes) || (antes & Atalho) != 0;
                Registro.Grava(Raiz.HKCU, p[1], p[2], Texto(tinha ? agora | Atalho : agora & ~Atalho), RegistryValueKind.String);
            }
            else OpRegistro.Restaura(o);
        }
    }

    // ---- servico ----------------------------------------------------------------
    public class OpServico : Op
    {
        public string Nome;
        public string InicioAlvo;

        public OpServico(string nome, string inicio) { Nome = nome; InicioAlvo = inicio; }

        public override string Tipo { get { return "servico"; } }
        public override string Alvo { get { return Nome; } }
        public override string Descricao { get { return "serviço " + Nome + " " + (InicioAlvo == "Disabled" ? "desativado" : InicioAlvo); } }

        public override bool NoAlvo() { return Servicos.Inicio(Nome) == InicioAlvo; }

        public override Original Captura()
        {
            Original o = Novo();
            o.Existia = Servicos.Existe(Nome);
            o.Valor = Servicos.Inicio(Nome);
            o.Extra = Servicos.Rodando(Nome) ? "rodando" : "";
            return o;
        }

        public override void Aplica(Original original)
        {
            Servicos.DefineInicio(Nome, InicioAlvo);
            if (InicioAlvo == "Disabled" && Servicos.Rodando(Nome))
            {
                try { Servicos.Para(Nome, true); } catch { }   // desativado ja basta; parar e bonus
            }
        }

        public static void Restaura(Original o)
        {
            if (!o.Existia || o.Valor == null) return;
            Servicos.DefineInicio(o.Alvo, o.Valor);
            if (o.Extra == "rodando" && !Servicos.Rodando(o.Alvo))
            {
                try { Servicos.Inicia(o.Alvo); } catch { }      // volta a iniciar no proximo boot de qualquer jeito
            }
        }
    }

    // ---- plano de energia ------------------------------------------------------
    // Cria uma copia do plano "Desempenho Maximo" (escondido no Windows) e ativa.
    public class OpPlano : Op
    {
        public override string Tipo { get { return "plano"; } }
        public override string Alvo { get { return "ativo"; } }
        public override string Descricao { get { return "plano de energia Desempenho Máximo"; } }

        public override bool NoAlvo() { return Energia.EhMaximo(Energia.Ativo()); }

        public override Original Captura()
        {
            Original o = Novo();
            o.Existia = true;
            o.Valor = Energia.Ativo().ToString();
            o.Extra = "";
            return o;
        }

        public override void Aplica(Original original)
        {
            Guid plano = Guid.Empty;
            if (!string.IsNullOrEmpty(original.Extra) && Energia.Existe(new Guid(original.Extra))) plano = new Guid(original.Extra);
            if (plano == Guid.Empty) plano = Energia.Planos().FirstOrDefault(Energia.EhMaximo);
            if (plano == Guid.Empty)
            {
                plano = Energia.Duplica(Energia.Maximo);
                original.Extra = plano.ToString();             // criado pelo app: apaga ao desfazer
            }
            Energia.Ativa(plano);
        }

        public static void Restaura(Original o)
        {
            var antes = new Guid(o.Valor);
            if (Energia.Existe(antes)) Energia.Ativa(antes);
            else Energia.Ativa(Energia.Equilibrado);
            if (!string.IsNullOrEmpty(o.Extra))
            {
                var criado = new Guid(o.Extra);
                if (Energia.Existe(criado) && Energia.Ativo() != criado) Energia.Apaga(criado);
            }
        }
    }

    // ---- bcdedit ---------------------------------------------------------------
    public class OpBcd : Op
    {
        public string Elemento, ValorAlvo;
        public OpBcd(string elemento, string valor) { Elemento = elemento; ValorAlvo = valor; }

        public override string Tipo { get { return "bcd"; } }
        public override string Alvo { get { return Elemento; } }
        public override string Descricao { get { return "bcdedit " + Elemento + " " + ValorAlvo; } }

        public override bool NoAlvo() { return Bcd.EhSim(Bcd.Le(Elemento)) == Bcd.EhSim(ValorAlvo); }

        public override Original Captura()
        {
            Original o = Novo();
            string v = Bcd.Le(Elemento);
            o.Existia = v != null;
            o.Valor = v;
            return o;
        }

        public override void Aplica(Original original) { Bcd.Define(Elemento, ValorAlvo); }

        public static void Restaura(Original o)
        {
            if (o.Existia) Bcd.Define(o.Alvo, Bcd.EhSim(o.Valor) ? "yes" : "no");
            else Bcd.Apaga(o.Alvo);
        }
    }
}
