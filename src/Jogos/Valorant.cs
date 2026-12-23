using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sato_fps
{
    public class ValorantInfo
    {
        public string Pasta, Exe, RiotClient;
        public string PastaConfig, ArquivoMaquina, ArquivoConta;
        public bool Instalado { get { return Exe != null; } }
    }

    // Valorant: o que fica no PC (GameUserSettings.ini: modo de tela, resolucao, VSync, limite de FPS)
    // da para corrigir; o resto (qualidade, nitidez...) fica na conta da Riot e o app so le.
    public static class Valorant
    {
        public const string Processo = "VALORANT-Win64-Shipping";
        public const string SecaoMaquina = "/Script/ShooterGame.ShooterGameUserSettings";

        // trocadas nos testes
        public static string RaizRiot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games");
        public static string RaizConfig = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"VALORANT\Saved\Config");

        public static ValorantInfo Acha()
        {
            var i = new ValorantInfo();
            try
            {
                string yaml = Path.Combine(RaizRiot, @"Metadata\valorant.live\valorant.live.product_settings.yaml");
                if (File.Exists(yaml))
                {
                    Match m = Regex.Match(File.ReadAllText(yaml), "product_install_full_path:\\s*\"([^\"]+)\"");
                    if (m.Success) i.Pasta = m.Groups[1].Value.Replace('/', '\\');
                }
                if (i.Pasta == null)
                {
                    string padrao = @"C:\Riot Games\VALORANT\live";
                    if (Directory.Exists(padrao)) i.Pasta = padrao;
                }
                if (i.Pasta != null)
                {
                    string exe = Path.Combine(i.Pasta, @"ShooterGame\Binaries\Win64\" + Processo + ".exe");
                    if (File.Exists(exe)) i.Exe = exe;
                    else if (File.Exists(Path.Combine(i.Pasta, "VALORANT.exe"))) i.Exe = Path.Combine(i.Pasta, "VALORANT.exe");
                }
                string json = Path.Combine(RaizRiot, "RiotClientInstalls.json");
                if (File.Exists(json))
                {
                    Match m = Regex.Match(File.ReadAllText(json), "\"rc_default\"\\s*:\\s*\"([^\"]+)\"");
                    if (m.Success) i.RiotClient = m.Groups[1].Value.Replace('/', '\\');
                }
                if (i.RiotClient != null && !File.Exists(i.RiotClient)) i.RiotClient = null;

                if (Directory.Exists(RaizConfig))
                {
                    i.PastaConfig = RaizConfig;
                    string maquina = Path.Combine(RaizConfig, @"WindowsClient\GameUserSettings.ini");
                    if (File.Exists(maquina)) i.ArquivoMaquina = maquina;
                    i.ArquivoConta = ArquivoDaConta(RaizConfig);
                }
            }
            catch (Exception e) { Log.Escreve("valorant", "achar", Sistema.Explica(e)); }
            return i;
        }

        // A conta do ultimo login fica em RiotLocalMachine.ini; a pasta dela comeca com esse id
        static string ArquivoDaConta(string raiz)
        {
            string conta = null;
            string local = Path.Combine(raiz, @"WindowsClient\RiotLocalMachine.ini");
            if (File.Exists(local)) Ini.Tenta(Ini.Le(local), "LastKnownUser", out conta);
            var candidatos = Directory.GetDirectories(raiz)
                .Select(d => Path.Combine(d, @"Windows\RiotUserSettings.ini")).Where(File.Exists).ToList();
            if (conta != null)
            {
                string daConta = candidatos.FirstOrDefault(f => new DirectoryInfo(f).Parent.Parent.Name.StartsWith(conta, StringComparison.OrdinalIgnoreCase));
                if (daConta != null) return daConta;
            }
            return candidatos.OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
        }

        public static bool Rodando() { return Jogo.Valorant.Rodando(); }

        public static string ModoTela(string v)
        {
            if (v == "0") return "Tela cheia";
            if (v == "1") return "Janela sem borda";
            if (v == "2") return "Janela";
            return v == null ? "padrão" : v;
        }

        public static string Qualidade(string v)
        {
            if (v == null) return "padrão";
            if (v == "0") return "Baixa";
            if (v == "1") return "Média";
            if (v == "2") return "Alta";
            if (v == "3") return "Altíssima";
            return v;
        }

        public static bool? Sim(Dictionary<string, string> d, string chave)
        {
            string v;
            if (!Ini.Tenta(d, chave, out v)) return null;
            return string.Equals(v, "True", StringComparison.OrdinalIgnoreCase) || v == "1";
        }

        public static string Valor(Dictionary<string, string> d, string chave)
        {
            string v;
            return Ini.Tenta(d, chave, out v) ? v : null;
        }

        // RiotUserSettings.ini usa nomes longos: EAresBoolSettingName::ImproveClarity
        public static string Conta(Dictionary<string, string> d, string tipo, string nome)
        {
            return Valor(d, "EAres" + tipo + "SettingName::" + nome);
        }

        public static List<Ajuste> Ajustes(ValorantInfo v)
        {
            var l = new List<Ajuste>();
            string arq = v.ArquivoMaquina;
            // com o jogo aberto so bloqueia se ainda tiver o que mudar (se ja esta certo, mostra "Ja estava assim")
            Func<Ajuste, Func<string>> motivo = aj => () => arq == null ? "abra o Valorant uma vez para ele criar as configurações"
                                      : Rodando() && !aj.CriaOps().All(o => o.NoAlvo()) ? "feche o Valorant antes (ele regrava o arquivo ao sair)" : null;

            var a = new Ajuste();
            a.Id = "valorant-tela-cheia"; a.Secao = "valorant"; a.Icone = Icones.Monitor;
            a.Titulo = "Valorant em tela cheia";
            a.Descricao = "Em tela cheia o jogo manda a imagem direto para o monitor, sem passar pela área de trabalho.";
            a.Nota = "Se o jogo voltar a outro modo, mude em Vídeo > Geral > Modo de exibição.";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => new List<Op> {
                new OpIni(arq, SecaoMaquina, "PreferredFullscreenMode", "0", Processo),
                new OpIni(arq, SecaoMaquina, "LastConfirmedFullscreenMode", "0", Processo) };
            a.NaoSeAplica = motivo(a);
            l.Add(a);

            a = new Ajuste();
            a.Id = "valorant-vsync"; a.Secao = "valorant"; a.Icone = Icones.Velocidade;
            a.Titulo = "VSync desligado no Valorant";
            a.Descricao = "Com VSync, o jogo espera o monitor antes de cada quadro, e o clique demora mais para aparecer.";
            a.Nota = "Sem VSync pode aparecer um corte na imagem (tearing) em movimentos rápidos.";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Comprovado";
            a.CriaOps = () => new List<Op> { new OpIni(arq, SecaoMaquina, "bUseVSync", "False", Processo) };
            a.NaoSeAplica = motivo(a);
            l.Add(a);
            return l;
        }

        // Para o catalogo achar os ajustes do Valorant no Restaurar e no desfazer tudo
        public static Ajuste Busca(string id)
        {
            if (id == null || !id.StartsWith("valorant-")) return null;
            return Ajustes(Acha()).FirstOrDefault(x => x.Id == id);
        }
    }

    // ---- arquivos .ini (formato da Unreal: [secao] e chave=valor) ----
    public static class Ini
    {
        public static Dictionary<string, string> Le(string arquivo)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (arquivo == null || !File.Exists(arquivo)) return d;
            foreach (string linha in LeLinhas(arquivo))
            {
                int i = linha.IndexOf('=');
                if (i <= 0 || linha.StartsWith("[") || linha.StartsWith(";")) continue;
                d[linha.Substring(0, i).Trim()] = linha.Substring(i + 1).Trim();
            }
            return d;
        }

        public static bool Tenta(Dictionary<string, string> d, string chave, out string valor) { return d.TryGetValue(chave, out valor); }

        static string[] LeLinhas(string arquivo)
        {
            using (var fs = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs, true))
                return sr.ReadToEnd().Replace("\r\n", "\n").Split('\n');
        }

        // Valor de uma chave dentro de uma secao (null se nao existe)
        public static string Le(string arquivo, string secao, string chave)
        {
            if (arquivo == null || !File.Exists(arquivo)) return null;
            string atual = null;
            foreach (string bruta in LeLinhas(arquivo))
            {
                string linha = bruta.Trim();
                if (linha.StartsWith("[") && linha.EndsWith("]")) { atual = linha.Substring(1, linha.Length - 2); continue; }
                if (!string.Equals(atual, secao, StringComparison.OrdinalIgnoreCase)) continue;
                int i = linha.IndexOf('=');
                if (i > 0 && string.Equals(linha.Substring(0, i).Trim(), chave, StringComparison.OrdinalIgnoreCase)) return linha.Substring(i + 1).Trim();
            }
            return null;
        }

        // Muda (ou cria) a chave mantendo o resto do arquivo, a codificacao e as quebras de linha
        public static void Define(string arquivo, string secao, string chave, string valor) { Muda(arquivo, secao, chave, valor); }
        public static void Remove(string arquivo, string secao, string chave) { Muda(arquivo, secao, chave, null); }

        static void Muda(string arquivo, string secao, string chave, string valor)
        {
            byte[] bytes = File.ReadAllBytes(arquivo);
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            string texto = new System.Text.UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            string fim = texto.Contains("\r\n") ? "\r\n" : "\n";
            var linhas = texto.Replace("\r\n", "\n").Split('\n').ToList();
            int inicioSecao = -1, fimSecao = linhas.Count, achou = -1;
            for (int i = 0; i < linhas.Count; i++)
            {
                string l = linhas[i].Trim();
                if (l.StartsWith("[") && l.EndsWith("]"))
                {
                    if (inicioSecao >= 0) { fimSecao = i; break; }
                    if (string.Equals(l.Substring(1, l.Length - 2), secao, StringComparison.OrdinalIgnoreCase)) inicioSecao = i;
                    continue;
                }
                if (inicioSecao < 0) continue;
                int k = l.IndexOf('=');
                if (k > 0 && string.Equals(l.Substring(0, k).Trim(), chave, StringComparison.OrdinalIgnoreCase)) { achou = i; }
            }
            if (valor == null)
            {
                if (achou < 0) return;
                linhas.RemoveAt(achou);
            }
            else if (achou >= 0) linhas[achou] = chave + "=" + valor;
            else if (inicioSecao >= 0)
            {
                int onde = fimSecao;
                while (onde - 1 > inicioSecao && linhas[onde - 1].Trim().Length == 0) onde--;   // antes das linhas em branco do fim da secao
                linhas.Insert(onde, chave + "=" + valor);
            }
            else
            {
                if (linhas.Count > 0 && linhas[linhas.Count - 1].Trim().Length > 0) linhas.Add("");
                linhas.Add("[" + secao + "]");
                linhas.Add(chave + "=" + valor);
                linhas.Add("");
            }
            string novo = string.Join(fim, linhas);
            var saida = new List<byte>();
            if (bom) saida.AddRange(new byte[] { 0xEF, 0xBB, 0xBF });
            saida.AddRange(new System.Text.UTF8Encoding(false).GetBytes(novo));
            File.WriteAllBytes(arquivo, saida.ToArray());
        }
    }

    // Um valor de um .ini de jogo. Extra guarda os processos que precisam estar fechados (separados por |).
    public class OpIni : Op
    {
        public string Arquivo, Secao, Item, Valor, Processo;
        public OpIni(string arquivo, string secao, string item, string valor, string processo)
        { Arquivo = arquivo; Secao = secao; Item = item; Valor = valor; Processo = processo; }

        public override string Tipo { get { return "ini"; } }
        public override string Alvo { get { return Arquivo + "|" + Secao + "|" + Item; } }
        public override string Descricao { get { return Path.GetFileName(Arquivo) + ": " + Item + " = " + Valor; } }
        public override bool PorUsuario { get { return true; } }

        public override bool NoAlvo() { return string.Equals(Ini.Le(Arquivo, Secao, Item), Valor, StringComparison.OrdinalIgnoreCase); }

        public override Original Captura()
        {
            Original o = Novo();
            o.Valor = Ini.Le(Arquivo, Secao, Item);
            o.Existia = o.Valor != null;
            o.Extra = Processo;
            return o;
        }

        static void ConfereFechado(string processo)
        {
            if (AlgumAberto(processo)) throw new InvalidOperationException("feche o jogo antes (ele regrava o arquivo ao sair)");
        }

        // "jogo|cliente": algum deles esta aberto?
        public static bool AlgumAberto(string processos)
        {
            if (string.IsNullOrEmpty(processos)) return false;
            foreach (string nome in processos.Split('|'))
            {
                Process[] p = Process.GetProcessesByName(nome);
                foreach (Process x in p) x.Dispose();
                if (p.Length > 0) return true;
            }
            return false;
        }

        public override void Aplica(Original original)
        {
            ConfereFechado(Processo);
            if (!File.Exists(Arquivo)) throw new FileNotFoundException("arquivo de configuração não encontrado", Arquivo);
            string copia = Path.Combine(Path.GetDirectoryName(Arquivo), Path.GetFileNameWithoutExtension(Arquivo) + ".antes-do-sato_fps" + Path.GetExtension(Arquivo));
            if (!File.Exists(copia)) File.Copy(Arquivo, copia);
            Ini.Define(Arquivo, Secao, Item, Valor);
        }

        public static void Restaura(Original o)
        {
            ConfereFechado(o.Extra);
            string[] p = o.Alvo.Split('|');
            if (p.Length < 3 || !File.Exists(p[0])) return;
            if (o.Existia) Ini.Define(p[0], p[1], p[2], o.Valor);
            else Ini.Remove(p[0], p[1], p[2]);
        }
    }
}
