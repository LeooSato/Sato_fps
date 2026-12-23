using System;
using System.Collections.Generic;
using System.Linq;

namespace Sato_fps
{
    public class Efeito
    {
        public string Id, Nome;
        public Func<bool> Le;
        public Action<bool> Define;
        public string RegCaminho, RegNome;      // efeitos guardados so no registro
        public bool Invertido, Padrao;
    }

    // Os 17 itens de "Opcoes de desempenho > Efeitos visuais" mais a transparencia do Windows 11.
    // ("Efeitos de animacao" das Configuracoes e o mesmo que "Animar controles", por isso nao repete.)
    public static class Efeitos
    {
        public const string IdAjuste = "efeitos-visuais";
        const string Avancado = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string Dwm = @"Software\Microsoft\Windows\DWM";

        static Efeito Spi(string id, string nome, uint pegar, uint mudar, bool noUiParam)
        {
            var e = new Efeito();
            e.Id = id; e.Nome = nome;
            e.Le = () => Sato_fps.Spi.Le(pegar, mudar);
            e.Define = v => Sato_fps.Spi.Define(mudar, v, noUiParam);
            return e;
        }

        static Efeito Reg(string id, string nome, string caminho, string valor, bool padrao, bool invertido)
        {
            var e = new Efeito();
            e.Id = id; e.Nome = nome;
            e.RegCaminho = caminho; e.RegNome = valor; e.Invertido = invertido; e.Padrao = padrao;
            e.Le = () =>
            {
                int? v = Registro.LeInt(Raiz.HKCU, caminho, valor);
                bool ligado = v.HasValue ? v.Value != 0 : (invertido ? !padrao : padrao);
                return invertido ? !ligado : ligado;
            };
            e.Define = v => Registro.Grava(Raiz.HKCU, caminho, valor, (invertido ? !v : v) ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
            return e;
        }

        static List<Efeito> lista;
        public static List<Efeito> Lista
        {
            get
            {
                if (lista == null)
                {
                    var j = new Efeito();
                    j.Id = "animar-janelas"; j.Nome = "Animar janelas ao minimizar e maximizar";
                    j.Le = Sato_fps.Spi.LeAnimacaoJanela; j.Define = Sato_fps.Spi.DefineAnimacaoJanela;
                    lista = new List<Efeito>
                    {
                        Spi("animar-controles", "Animar controles e elementos dentro das janelas", 0x1042, 0x1043, false),
                        j,
                        Reg("animar-barra", "Animações na barra de tarefas", Avancado, "TaskbarAnimations", true, false),
                        Reg("peek", "Habilitar o Peek", Dwm, "EnableAeroPeek", true, false),
                        Spi("menus", "Esmaecer ou deslizar menus", 0x1002, 0x1003, false),
                        Spi("dicas", "Esmaecer ou deslizar dicas de ferramenta", 0x1016, 0x1017, false),
                        Spi("itens-menu", "Esmaecer itens de menu depois do clique", 0x1014, 0x1015, false),
                        Spi("sombra-ponteiro", "Sombra sob o ponteiro do mouse", 0x101A, 0x101B, false),
                        Spi("sombra-janelas", "Sombras sob as janelas", 0x1024, 0x1025, false),
                        Spi("arrastar", "Mostrar o conteúdo da janela ao arrastar", 0x0026, 0x0025, true),
                        Reg("miniaturas", "Miniaturas em vez de ícones nas pastas", Avancado, "IconsOnly", true, true),
                        Reg("selecao", "Retângulo de seleção translúcido", Avancado, "ListviewAlphaSelect", true, false),
                        Reg("miniaturas-barra", "Guardar miniaturas da barra de tarefas", Dwm, "AlwaysHibernateThumbnails", false, false),
                        Spi("fontes", "Suavizar bordas das fontes de tela", 0x004A, 0x004B, true),
                        Spi("rolagem", "Rolar listas suavemente", 0x1006, 0x1007, false),
                        Reg("sombra-icones", "Sombra nos nomes dos ícones da área de trabalho", Avancado, "ListviewShadow", true, false),
                        Spi("combo", "Deslizar caixas de seleção ao abrir", 0x1004, 0x1005, false),
                        Reg("transparencia", "Efeitos de transparência", @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", true, false),
                    };
                }
                return lista;
            }
        }

        // Chave geral das animacoes de interface: precisa estar ligada para os itens acima valerem
        static Efeito geral;
        static Efeito Geral { get { if (geral == null) geral = Spi("efeitos-ui", "Efeitos de interface (chave geral)", 0x103E, 0x103F, false); return geral; } }

        public static Efeito Busca(string id)
        {
            if (id == Geral.Id) return Geral;
            return Lista.FirstOrDefault(e => e.Id == id);
        }

        public static readonly string[] Perfis = { "melhor", "equilibrado", "desempenho" };

        public static string NomePerfil(string p)
        {
            switch (p)
            {
                case "melhor": return "Melhor visual";
                case "equilibrado": return "Equilibrado";
                case "desempenho": return "Desempenho";
                default: return "Personalizado";
            }
        }

        public static Dictionary<string, bool> Perfil(string p)
        {
            string[] ligados;
            switch (p)
            {
                case "melhor": ligados = Lista.Select(e => e.Id).ToArray(); break;
                case "equilibrado": ligados = new[] { "fontes", "miniaturas", "arrastar", "selecao", "sombra-icones", "sombra-janelas" }; break;
                case "desempenho": ligados = new[] { "fontes", "miniaturas" }; break;
                default: return null;
            }
            return Lista.ToDictionary(e => e.Id, e => ligados.Contains(e.Id));
        }

        public static Dictionary<string, bool> Atual()
        {
            var d = new Dictionary<string, bool>();
            foreach (Efeito e in Lista)
            {
                try { d[e.Id] = e.Le(); } catch { d[e.Id] = false; }
            }
            return d;
        }

        public static string PerfilDe(Dictionary<string, bool> estado)
        {
            foreach (string p in Perfis)
            {
                var alvo = Perfil(p);
                if (alvo.All(kv => estado.ContainsKey(kv.Key) && estado[kv.Key] == kv.Value)) return p;
            }
            return "personalizado";
        }

        public static Ajuste AjusteAtual() { return Ajuste(Atual()); }

        public static Ajuste Ajuste(Dictionary<string, bool> alvo)
        {
            var a = new Ajuste();
            a.Id = IdAjuste; a.Titulo = "Efeitos visuais"; a.Secao = "efeitos"; a.Icone = Icones.Efeitos;
            a.CriaOps = () =>
            {
                var ops = new List<Op>();
                ops.Add(new OpEfeito(Geral, true));
                foreach (Efeito e in Lista)
                {
                    if (!alvo.ContainsKey(e.Id)) continue;
                    if (e.RegNome == null) { ops.Add(new OpEfeito(e, alvo[e.Id])); continue; }
                    bool bruto = e.Invertido ? !alvo[e.Id] : alvo[e.Id];
                    bool padrao = e.Invertido ? !e.Padrao : e.Padrao;
                    var op = OpRegistro.Dword(Raiz.HKCU, e.RegCaminho, e.RegNome, bruto ? 1 : 0, padrao ? 1 : 0);
                    op.Rotulo = e.Nome + (alvo[e.Id] ? ": ligado" : ": desligado");
                    ops.Add(op);
                }
                ops.Add(OpRegistro.Dword(Raiz.HKCU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 3, null));
                return ops;
            };
            a.DepoisDeMudar = Sistema.AvisaMudancas;
            return a;
        }
    }

    public class OpEfeito : Op
    {
        public Efeito Efeito;
        public bool Ligado;
        public OpEfeito(Efeito e, bool ligado) { Efeito = e; Ligado = ligado; }

        public override string Tipo { get { return "efeito"; } }
        public override string Alvo { get { return Efeito.Id; } }
        public override string Descricao { get { return Efeito.Nome + (Ligado ? ": ligado" : ": desligado"); } }
        public override bool PorUsuario { get { return true; } }

        public override bool NoAlvo() { return Efeito.Le() == Ligado; }

        public override Original Captura()
        {
            Original o = Novo();
            o.Existia = true;
            o.Valor = Efeito.Le() ? "1" : "0";
            o.Descricao = Efeito.Nome;
            return o;
        }

        public override void Aplica(Original original) { Efeito.Define(Ligado); }

        public static void Restaura(Original o)
        {
            Efeito e = Efeitos.Busca(o.Alvo);
            if (e == null) throw new InvalidOperationException("efeito desconhecido: " + o.Alvo);
            e.Define(o.Valor == "1");
        }
    }
}
