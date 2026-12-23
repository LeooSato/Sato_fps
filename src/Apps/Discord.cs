using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Sato_fps
{
    public class DiscordInfo
    {
        public string Pasta, Versao, Configuracoes, Atalho;
        public bool Instalado { get { return Pasta != null || Configuracoes != null; } }
    }

    // Discord: aceleracao por hardware fica em %APPDATA%\discord\settings.json.
    // A sobreposicao e o resto ficam guardados num formato do proprio Discord: o app so explica onde mudar.
    public static class Discord
    {
        public const string Processo = "Discord";
        public const string IdAceleracao = "discord-aceleracao";

        // trocadas nos testes
        public static string PastaApp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Discord");
        public static string PastaDados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "discord");
        public static bool NaoMexerNoProcesso;      // testes: nao fecha nem abre o Discord de verdade

        public static DiscordInfo Acha()
        {
            var i = new DiscordInfo();
            try
            {
                if (File.Exists(Path.Combine(PastaApp, "Update.exe")))
                {
                    i.Pasta = PastaApp;
                    i.Versao = Directory.GetDirectories(PastaApp, "app-*").Select(d => Path.GetFileName(d).Substring(4))
                        .OrderByDescending(v => { Version x; return Version.TryParse(v, out x) ? x : new Version(0, 0); }).FirstOrDefault();
                }
                string cfg = Path.Combine(PastaDados, "settings.json");
                if (File.Exists(cfg)) i.Configuracoes = cfg;
                string menu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), @"Discord Inc\Discord.lnk");
                if (File.Exists(menu)) i.Atalho = menu;
            }
            catch (Exception e) { Log.Escreve("discord", "achar", Sistema.Explica(e)); }
            return i;
        }

        public static bool Rodando()
        {
            Process[] p = Process.GetProcessesByName(Processo);
            foreach (Process x in p) x.Dispose();
            return p.Length > 0;
        }

        public static long MemoriaMB()
        {
            long soma = 0;
            foreach (Process p in Process.GetProcessesByName(Processo))
            {
                try { soma += p.WorkingSet64; } catch { }
                p.Dispose();
            }
            return soma / (1024 * 1024);
        }

        // Fecha todos os processos do Discord (pelo X ele so vai para a bandeja). Devolve se estava aberto.
        public static bool Fecha()
        {
            if (NaoMexerNoProcesso) return false;
            Process[] lista = Process.GetProcessesByName(Processo);
            if (lista.Length == 0) return false;
            foreach (Process p in lista)
            {
                try { p.Kill(); } catch { }
            }
            var prazo = DateTime.Now.AddSeconds(8);
            foreach (Process p in lista)
            {
                try { p.WaitForExit(Math.Max(0, (int)(prazo - DateTime.Now).TotalMilliseconds)); } catch { }
                p.Dispose();
            }
            Thread.Sleep(500);      // o Discord libera o settings.json um pouco depois
            return true;
        }

        // Abre como a pessoa (nao como administrador), pelo atalho do Menu Iniciar se existir
        public static void Abre()
        {
            if (NaoMexerNoProcesso) return;
            DiscordInfo i = Acha();
            if (i.Atalho != null) Sistema.AbreComoUsuario(i.Atalho, null);
            else if (i.Pasta != null) Sistema.AbreComoUsuario(Path.Combine(i.Pasta, "Update.exe"), "--processStart Discord.exe");
        }

        // ---- settings.json ----
        public static Dictionary<string, object> LeJson(string arquivo)
        {
            if (arquivo == null || !File.Exists(arquivo)) return new Dictionary<string, object>();
            string texto = File.ReadAllText(arquivo, Encoding.UTF8);
            var d = new JavaScriptSerializer().DeserializeObject(texto) as Dictionary<string, object>;
            return d ?? new Dictionary<string, object>();
        }

        public static void GravaJson(string arquivo, Dictionary<string, object> d)
        {
            string texto = new JavaScriptSerializer().Serialize(d);
            string tmp = arquivo + ".sato_fps.tmp";
            File.WriteAllText(tmp, texto, new UTF8Encoding(false));
            if (File.Exists(arquivo)) File.Replace(tmp, arquivo, null);
            else File.Move(tmp, arquivo);
        }

        public static Ajuste AjusteAceleracao()
        {
            DiscordInfo info = Acha();
            string arq = info.Configuracoes ?? Path.Combine(PastaDados, "settings.json");
            var a = new Ajuste();
            a.Id = IdAceleracao; a.Secao = "discord"; a.Icone = Icones.Mensagem;
            a.Titulo = "Discord sem aceleração por hardware";
            a.Descricao = "O Discord para de usar a placa de vídeo para desenhar a janela e usa o processador. Sobra um pouco de placa para o jogo.";
            a.Nota = "Compartilhar tela e ver transmissões pode ficar mais pesado. Se travar, desfaça.";
            a.Efeitos = new[] { "Mais FPS", "Menos coisa rodando" }; a.Prova = "Efeito pequeno";
            a.Confirmar = "O Discord vai fechar e abrir de novo para valer. Se você estiver numa chamada, ela cai.";
            a.NaoSeAplica = () => info.Instalado ? null : "o Discord não está instalado";
            a.CriaOps = () => new List<Op> { new OpDiscord(arq, "enableHardwareAcceleration", false) };
            a.DepoisDeMudar = () => { if (OpDiscord.Fechou) { OpDiscord.Fechou = false; Abre(); } };
            return a;
        }
    }

    // Um valor do settings.json do Discord. Fecha o Discord antes de gravar (ele regrava o arquivo).
    public class OpDiscord : Op
    {
        public string Arquivo, Item;
        public object Valor;
        public static bool Fechou;         // o app fechou o Discord: DepoisDeMudar abre de novo

        public OpDiscord(string arquivo, string item, object valor) { Arquivo = arquivo; Item = item; Valor = valor; }

        public override string Tipo { get { return "discord"; } }
        public override string Alvo { get { return Arquivo + "|" + Item; } }
        public override string Descricao { get { return "Discord: " + Item + " = " + new JavaScriptSerializer().Serialize(Valor); } }
        public override bool PorUsuario { get { return true; } }

        public override bool NoAlvo()
        {
            object v;
            return Discord.LeJson(Arquivo).TryGetValue(Item, out v) && Equals(v, Valor);
        }

        public override Original Captura()
        {
            Original o = Novo();
            object v;
            o.Existia = Discord.LeJson(Arquivo).TryGetValue(Item, out v);
            o.Valor = o.Existia ? new JavaScriptSerializer().Serialize(v) : null;
            return o;
        }

        public override void Aplica(Original original)
        {
            if (Discord.Fecha()) Fechou = true;
            Dictionary<string, object> d = Discord.LeJson(Arquivo);
            d[Item] = Valor;
            Directory.CreateDirectory(Path.GetDirectoryName(Arquivo));
            Discord.GravaJson(Arquivo, d);
        }

        public static void Restaura(Original o)
        {
            string[] p = o.Alvo.Split('|');
            if (p.Length < 2 || !File.Exists(p[0])) return;
            if (Discord.Fecha()) Fechou = true;
            Dictionary<string, object> d = Discord.LeJson(p[0]);
            if (o.Existia) d[p[1]] = new JavaScriptSerializer().DeserializeObject(o.Valor);
            else d.Remove(p[1]);
            Discord.GravaJson(p[0], d);
        }
    }
}
