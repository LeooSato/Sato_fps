using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Sato_fps
{
    // Config de um pro no CS2. O jogador e a pagina sao inventados: nenhum dado de site entra aqui.
    static partial class Testes
    {
        // O exemplo publico da documentacao do formato
        const string CodigoExemplo = "CSvbPubOq37zTGqtsPTP5QTrp5CB4xFXiKRLfzJsm49ZRe";

        static string ErroMira(string codigo) { try { Mira.DoCodigo(codigo); return null; } catch (FormatException e) { return e.Message; } }

        [Teste("mira do CS2: codigo novo e antigo")]
        static void TesteMira()
        {
            Mira m = Mira.DoCodigo(CodigoExemplo);
            Confere(m.Estilo == 2 && m.Ponto && !m.T && !m.SegueCoice && m.Contorno == 0 && m.R == 255 && m.G == 0 && m.B == 0 && m.A == 255, "exemplo oficial: estilo e cor");
            Confere(m.Espaco == 0 && m.Tamanho == 5 && m.Espessura == 1 && m.LimiteAbertura == 181 && m.Divisao == 3 && m.Altura == 768, "exemplo oficial: tamanhos");
            Confere(m.AlfaDentro == 1 && m.AlfaFora == 0.35 && m.ProporcaoDivisao == 0 && m.EscalaLuneta == 1 && !m.LunetaComCor && m.ContornoA == 255, "exemplo oficial: transparências e luneta");
            Confere(m.Codigo() == CodigoExemplo, "exemplo oficial: o código sai idêntico");

            bool iguais = true;
            for (int n = 0; n < 300; n++)
            {
                var a = new Mira { Estilo = sorte.Next(10), Contorno = sorte.Next(3), Espessura = sorte.Next(33), Espaco = sorte.Next(-3840, 3841), Tamanho = sorte.Next(256), LimiteAbertura = sorte.Next(256), Divisao = sorte.Next(128),
                    Altura = sorte.Next(480, 4321), R = sorte.Next(256), G = sorte.Next(256), B = sorte.Next(256), A = sorte.Next(256), ContornoR = sorte.Next(256), ContornoG = sorte.Next(256), ContornoB = sorte.Next(256),
                    ContornoA = sorte.Next(256), SegueCoice = sorte.Next(2) == 0, Ponto = sorte.Next(2) == 0, T = sorte.Next(2) == 0, LunetaComCor = sorte.Next(2) == 0, AlfaDentro = sorte.Next(101) / 100.0,
                    AlfaFora = Math.Round(sorte.Next(30, 101) / 100.0, 2), ProporcaoDivisao = sorte.Next(101) / 100.0, EscalaLuneta = Math.Round(sorte.Next(10, 201) / 100.0, 2) };
                Mira b = Mira.DoCodigo(a.Codigo());
                if (!a.Campos().SequenceEqual(b.Campos())) { iguais = false; Console.WriteLine("    " + a.Codigo()); }
                Mira c = Mira.DosCampos(k => a.Campos().Where(x => x.Key == k).Select(x => x.Value).FirstOrDefault());
                if (c == null || c.Codigo() != a.Codigo()) { iguais = false; Console.WriteLine("    campos: " + a.Codigo()); }
            }
            Confere(iguais, "300 miras sorteadas: código e campos vão e voltam iguais");

            Confere(ErroMira(CodigoExemplo.Substring(0, 45) + "f").Contains("não confere"), "uma letra trocada é recusada");
            Confere(ErroMira(CodigoExemplo.Substring(0, 40)).Contains("completo") && ErroMira("CSGO-aaaaa").Contains("completo"), "código cortado");
            Confere(ErroMira("CS" + new string('9', 44)).Contains("não é válido"), "número maior do que cabe");
            // os tres da pagina de documentacao do formato antigo, refeitos aqui byte a byte
            Confere(ErroMira(CodigoAntigo(1, 0)).Contains("antes de setembro de 2026"), "versão 1: recusa e explica");
            m = Mira.DoCodigo(CodigoAntigo(3, 0));
            Confere(m.Estilo == 4 && m.Contorno == 1 && m.R == 10 && m.G == 20 && m.B == 30 && m.A == 200 && m.Espaco == 2 && m.Tamanho == 7 && m.Espessura == 3 && m.Altura == 960, "versão 3: já em pixels");
            Confere(m.Divisao == 5 && m.AlfaDentro == 0.5 && m.AlfaFora == 0.35 && m.ProporcaoDivisao == 0.25 && m.LimiteAbertura == 90, "versão 3: abertura");
            m = Mira.DoCodigo(CodigoAntigo(4, 2));
            Confere(m.Contorno == 2 && Mira.DoCodigo(m.Codigo()).Contorno == 2 && m.Codigo().Length == 46, "versão 4: meio contorno, e vira código novo");
        }

        static string CodigoAntigo(int versao, int contorno)
        {
            var b = new byte[18];
            b[1] = (byte)versao; b[2] = (byte)(4 | (versao == 3 ? 32 : 0)); b[3] = 10; b[4] = 20; b[5] = 30; b[6] = 200; b[7] = 2; b[8] = 7; b[9] = 90;
            BitConverter.GetBytes((uint)(5 | 10 << 7 | 1 << 12 | 25 << 16 | 3 << 23 | contorno << 28)).CopyTo(b, 10);
            b[14] = 960 & 255; b[15] = 960 >> 8;
            int soma = 0; for (int i = 1; i < 18; i++) soma += b[i]; b[0] = (byte)soma;
            const string letras = "ABCDEFGHJKLMNOPQRSTUVWXYZabcdefhijkmnopqrstuvwxyz23456789";
            var n = new List<int>(b.Select(x => (int)x)); string s = "";
            for (int i = 0; i < 25; i++) { int r = 0; for (int k = 0; k < 18; k++) { int v = r * 256 + n[k]; n[k] = v / 57; r = v % 57; } s += letras[r]; }
            return "CSGO-" + string.Join("-", Enumerable.Range(0, 5).Select(i => s.Substring(i * 5, 5)));
        }

        [Teste("config de um pro: o que a pessoa cola")]
        static void TestePedidoPro()
        {
            Func<string, string> nome = t => ConfigPro.Entende(t).Nome;
            Confere(nome("https://prosettings.net/players/exemplo/") == "exemplo" && nome(" prosettings.net/players/Exemplo ") == "exemplo" && nome("https://www.prosettings.net/players/exemplo/?a=1#cs2_mouse") == "exemplo", "link de todo jeito");
            Confere(nome("ExEmPlO") == "exemplo" && nome("Zé da Mira") == "ze-da-mira" && nome("m0-x") == "m0-x", "nome do pro");
            foreach (string ruim in new[] { "https://prosettings.net.golpe.com/players/exemplo/", "https://golpe.com/prosettings.net/players/exemplo/", "file:///C:/Windows/win.ini", "https://prosettings.net@golpe.com/players/exemplo",
                "golpe.com/players/exemplo", "https://prosettings.net/lists/cs2/", "https://prosettings.net/players/../wp-admin/", "https://prosettings.net/players/a/b", "", "???", new string('a', 60) })
                Confere(nome(ruim) == null && ConfigPro.Entende(ruim).Erro != null, "recusa: " + (ruim.Length > 50 ? "nome enorme" : ruim));
            PedidoPro p = ConfigPro.Entende(CodigoExemplo);
            Confere(p.Mira != null && p.Nome == null && p.Erro == null, "código de mira, sem internet");
            Confere(ConfigPro.Entende(CodigoAntigo(1, 0)).Erro.StartsWith("Este código é de antes"), "código antigo: explica");
            Confere(ConfigPro.Permitido(new Uri("https://prosettings.net/players/x/")) && ConfigPro.Permitido(new Uri("https://www.prosettings.net/players/x/")) && !ConfigPro.Permitido(new Uri("http://prosettings.net/players/x/")) &&
                    !ConfigPro.Permitido(new Uri("https://prosettings.net:8443/players/x/")) && !ConfigPro.Permitido(new Uri("https://a.prosettings.net/")) && !ConfigPro.Permitido(new Uri("https://golpe.com/")), "só o site certo, só com https");
        }

        static string Linhas(params string[] campos)
        {
            return "<table class=\"settings\"><tbody>" + string.Join("", campos.Select(c => { string[] p = c.Split('='); return "<tr class=\"format-number field-" + p[0] + "(px)\" data-field=\"" + p[0] + "\"><th>" + p[0] + "</th><td>" + p[1] + "</td></tr>"; })) + "</tbody></table>";
        }

        static string PaginaDoPro(string mira, string video)
        {
            return "<!DOCTYPE html><html><body><h1>Exemplo &amp; Cia</h1><div class=\"last_updated\"><span>Last updated: <time datetime=\"2026-12-05T10:00:00+01:00\">Dec 5, 2026</time></span></div>" +
                "<section id=\"cs2_mouse\" class=\"settings-group\">" + Linhas("dpi=800", "sensitivity=1.5", "zoom_sensitivity_ratio_mouse=0.9", "hz=2000") + "</section>" +
                "<section id=\"cs2_crosshair\" class=\"settings-group\">" + mira + "</section>" +
                "<section id=\"cs2_viewmodel\" class=\"settings-group\">" + Linhas("viewmodel_fov=60", "viewmodel_offset_x=1", "viewmodel_offset_y=0.5", "viewmodel_offset_z=-1.5") + "</section>" +
                "<section id=\"cs2_launch_options\"><h3>Launch</h3><div><pre>-novid -high</pre></div></section>" +
                "<section id=\"cs2_video_settings\" class=\"settings-group section--parent\"><section id=\"video\" class=\"section--child\">" + Linhas("resolution=1280x960", "scaling_mode=Stretched", "display_mode=Fullscreen", "brightness=90%") + "</section>" +
                "<section id=\"advanced_video\" class=\"section--child\">" + video + "</section></section>" +
                "<section id=\"cs2_hud\">" + Linhas("hud_scaling=0.95", "cl_hud_color=Pink") + "</section><section id=\"cs2_radar\">" + Linhas("cl_radar_always_centered=No", "cl_radar_hud_scale=1.1", "cl_radar_scale=0.4") + "</section>" +
                "<section id=\"valorant_video_settings\"><section id=\"video\" class=\"section--child\">" + Linhas("resolution=1920x1080", "max_fps=999") + "</section></section>" +
                "<div class=\"comentario\">usem a minha: " + CodigoExemplo + " &lt;tr data-field=&quot;viewmodel_fov&quot;&gt;</div></body></html>";
        }

        static readonly string MiraDoPro = Linhas("cl_crosshairstyle=Static Cross", "cl_crosshair_recoil=No", "cl_crosshairdot=Yes", "cl_crosshair_length=3", "cl_crosshair_thickness=2", "cl_crosshair_gap=1", "cl_crosshair_drawoutline=Half Outline",
            "cl_crosshaircolor_r=12", "cl_crosshaircolor_g=200", "cl_crosshaircolor_b=90", "cl_crosshaircolor_a=230", "cl_crosshair_screen_height=960", "cl_crosshair_sniper_width=2", "cl_ironsight_dot_scale=0.5");
        static readonly string VideoDoPro = Linhas("multisampling_anti-aliasing_mode=8x MSAA", "global_shadow_quality=Low", "dynamic_shadows=All", "texture_filtering_mode=Anisotropic 4x", "ambient_occlusion=Disabled",
            "high_dynamic_range=Quality", "fidelityfx_super_resolution=Disabled (Highest Quality)", "boost_player_contrast=Enabled", "wait_for_vertical_sync=Disabled", "shader_detail=Extreme", "campo_novo=1", "max_fps=500");

        [Teste("config de um pro: ler a pagina")]
        static void TestePaginaDoPro()
        {
            Pro p = ConfigPro.Le(PaginaDoPro(MiraDoPro, VideoDoPro));
            Confere(p.Nome == "Exemplo & Cia" && p.Atualizado == "05/12/2026", "nome e data");
            Confere(p.Mira != null && p.Mira.Estilo == 4 && p.Mira.Tamanho == 3 && p.Mira.Contorno == 2 && p.Mira.Ponto && p.Mira.G == 200 && p.Mira.Altura == 960 && p.Mira.Precisao == 2, "mira da tabela, não a do comentário");
            Confere(p.Campo("cs2_video_settings", "max_fps") == "500" && p.Campo("valorant_video_settings", "max_fps") == "999", "o vídeo do Valorant não se mistura");
            Confere(p.NaoEntendi.Count == 1 && p.NaoEntendi[0] == "Sombreadores (Extreme)", "opção que não conheço vai para a lista");
            var ver = ConfigPro.SoParaVer(p);
            Confere(ver.Any(v => v.Key == "Imagem" && v.Value == "Esticada") && ver.Any(v => v.Value == "-novid -high") && ver.Any(v => v.Value == "800 DPI, 2000 Hz"), "o que só dá para ver");
            Confere(ConfigPro.Sensibilidade(p, 400) == 3 && ConfigPro.Sensibilidade(p, 1600) == 0.75 && ConfigPro.Sensibilidade(p, 0) == null, "sensibilidade no DPI da pessoa");

            Confere(ConfigPro.Le(PaginaDoPro(MiraDoPro.Replace("<td>3</td>", "<td>2.5</td>"), VideoDoPro)).MiraAntiga, "mira na escala antiga: não usa");
            Confere(ConfigPro.Le(PaginaDoPro(MiraDoPro.Replace("<td>200</td>", "<td>900</td>"), VideoDoPro)).Mira == null, "cor fora da faixa: não usa");
            Confere(Erro(() => ConfigPro.Le("<h1>Fulano</h1><section id=\"valorant_mouse\">" + Linhas("dpi=800") + "</section>")).Contains("Fulano não tem config de CS2"), "jogador sem CS2");
            Confere(Erro(() => ConfigPro.Le("<html>manutenção</html>")).Contains("não achei"), "página que mudou");

            using (var srv = new Servidor())
            {
                string antes = ConfigPro.Base;
                try
                {
                    ConfigPro.Base = srv.Endereco + "/players/";
                    srv.Arquivos["/players/exemplo/"] = Encoding.UTF8.GetBytes(PaginaDoPro(MiraDoPro, VideoDoPro));
                    srv.Arquivos["/players/gigante/"] = new byte[3 * 1024 * 1024 + 10];
                    srv.Manda["/players/velho/"] = "/players/exemplo/";
                    srv.Manda["/players/fora/"] = "http://127.0.0.1:1/players/exemplo/";
                    srv.Manda["/players/roda/"] = "/players/roda/";
                    Confere(ConfigPro.Busca("exemplo").Mira != null && ConfigPro.Busca("velho").Nome == "Exemplo & Cia", "busca e segue mudança de endereço dentro do site");
                    Confere(Erro(() => ConfigPro.Busca("fora")).Contains("outro endereço"), "não segue para fora do site");
                    Confere(Erro(() => ConfigPro.Busca("roda")).Contains("de uma página para outra") && Erro(() => ConfigPro.Busca("gigante")).Contains("maior"), "volta sem fim e página enorme");
                    Exception e404 = null; try { ConfigPro.Busca("ninguem"); } catch (Exception e) { e404 = e; }
                    Confere(ConfigPro.NaoAchou(e404), "pro que não existe");
                }
                finally { ConfigPro.Base = antes; }
            }
            Exception fora = null; try { Rede.Pagina("http://127.0.0.1:1/", 100, u => true); } catch (Exception e) { fora = e; }
            Confere(ConfigPro.ExplicaErro(fora).Contains("sem conexão"), "sem internet");
        }

        static Cs2Info Cs2DeTeste(string sub)
        {
            string d = Path.Combine(pasta, sub); Directory.CreateDirectory(d);
            var cs = new Cs2Info { ArquivoVideo = Path.Combine(d, "cs2_video.txt"), ArquivoUsuario = Path.Combine(d, "cs2_user_convars_0_slot0.vcfg"), ArquivoMaquina = Path.Combine(d, "cs2_machine_convars.vcfg") };
            var sem = new UTF8Encoding(false);
            File.WriteAllText(cs.ArquivoVideo, "\"video.cfg\"\n{\n\t\"setting.defaultres\"\t\t\"1920\"\n\t\"setting.defaultresheight\"\t\t\"1080\"\n\t\"setting.refreshrate_numerator\"\t\t\"240\"\n\t\"setting.refreshrate_denominator\"\t\t\"1\"\n" +
                "\t\"setting.fullscreen\"\t\t\"1\"\n\t\"setting.coop_fullscreen\"\t\t\"1\"\n\t\"setting.aspectratiomode\"\t\t\"1\"\n\t\"setting.mat_vsync\"\t\t\"0\"\n\t\"setting.msaa_samples\"\t\t\"0\"\n\t\"setting.r_csgo_cmaa_enable\"\t\t\"1\"\n" +
                "\t\"setting.videocfg_shadow_quality\"\t\t\"2\"\n\t\"setting.videocfg_dynamic_shadows\"\t\t\"1\"\n\t\"setting.r_texturefilteringquality\"\t\t\"0\"\n\t\"setting.videocfg_ao_detail\"\t\t\"0\"\n\t\"setting.videocfg_hdr_detail\"\t\t\"3\"\n" +
                "\t\"setting.videocfg_fsr_detail\"\t\t\"0\"\n}\n", sem);
            var minha = new Mira { Estilo = 4, Tamanho = 8, Espessura = 1, Espaco = 4, R = 1, G = 2, B = 3, Precisao = 1 };
            // o jogo mistura sim/nao com numero, e o nome da pessoa pode ser qualquer coisa
            File.WriteAllText(cs.ArquivoUsuario, "\"config\"\r\n{\r\n\t\"convars\"\r\n\t{\r\n\t\t\"name\"\t\t\"sensitivity\"\r\n" + string.Join("", minha.Campos().Select(c => "\t\t\"" + c.Key + "\"\t\t\"" +
                (c.Key == "cl_crosshairdot" || c.Key == "cl_crosshair_t" || c.Key == "cl_crosshair_recoil" ? (c.Value == "1" ? "true" : "false") : c.Value) + "\"\r\n")) +
                "\t\t\"option_duck_method\"\t\t\"false\"\r\n\t\t\"sensitivity\"\t\t\"2.000000\"\r\n\t\t\"viewmodel_fov\"\t\t\"68\"\r\n\t\t\"viewmodel_offset_x\"\t\t\"1.0\"\r\n\t\t\"viewmodel_offset_y\"\t\t\"0\"\r\n\t\t\"viewmodel_offset_z\"\t\t\"0\"\r\n" +
                "\t\t\"zoom_sensitivity_ratio\"\t\t\"1\"\r\n\t}\r\n}\r\n", sem);
            File.WriteAllText(cs.ArquivoMaquina, "\"config\"\n{\n\t\"convars\"\n\t{\n\t\t\"cl_hud_color\"\t\t\"4\"\n\t\t\"cl_hud_radar_scale\"\t\t\"1\"\n\t\t\"cl_radar_always_centered\"\t\t\"true\"\n\t\t\"cl_radar_scale\"\t\t\"0.7\"\n" +
                "\t\t\"hud_scaling$3\"\t\t\"1\"\n\t\t\"r_player_visibility_mode\"\t\t\"0\"\n\t\t\"viewmodel_presetpos\"\t\t\"2\"\n\t}\n}\n", sem);
            return cs;
        }

        static string[] Tres(Cs2Info cs) { return new[] { cs.ArquivoVideo, cs.ArquivoUsuario, cs.ArquivoMaquina }.Select(f => Convert.ToBase64String(File.ReadAllBytes(f))).ToArray(); }

        static InfoMonitor Tela(params int[] modos)
        {
            var m = new InfoMonitor();
            for (int i = 0; i < modos.Length; i += 3) m.Modos.Add(new[] { modos[i], modos[i + 1], modos[i + 2] });
            return m;
        }

        // Full HD sem 1280x960, como o de muita gente
        static readonly InfoMonitor FullHd = Tela(1024, 768, 60, 1152, 864, 60, 1152, 864, 200, 1280, 1024, 240, 1440, 1080, 240, 1680, 1050, 240, 1920, 1080, 60, 1920, 1080, 240);

        [Teste("config de um pro: aplicar e voltar")]
        static void TesteAplicaPro()
        {
            Cs2Info cs = Cs2DeTeste("pro");
            InfoMonitor tela = Tela(1280, 960, 60, 1280, 960, 320, 1920, 1080, 320);
            string[] antes = Tres(cs);
            Pro p = ConfigPro.Le(PaginaDoPro(MiraDoPro, VideoDoPro));
            List<GrupoPro> l = ConfigPro.Compara(p, cs, tela, 400);
            Confere(string.Join(",", l.Select(g => g.Id)) == "mira,resolucao,video,viewmodel,radar,sensibilidade" && l.All(g => g.Motivo == null), "seis grupos");
            Confere(Tres(cs).SequenceEqual(antes) && Backup.Todos().Count == 0, "comparar não muda nada");
            Func<string, string, ItemPro> item = (gr, ro) => l.First(x => x.Id == gr).Itens.First(x => x.Rotulo == ro);
            Confere(!item("video", "Antisserrilhado").Marcado && item("video", "Antisserrilhado").Meu == "CMAA2" && item("video", "Antisserrilhado").Dele == "8x MSAA" && item("video", "Antisserrilhado").Aviso != null, "o que pesa mais vem desmarcado, com aviso");
            Confere(item("video", "Sombras").Marcado && item("video", "Sombras").Aviso == null && item("video", "Sombras dinâmicas").Igual && !item("video", "High Dynamic Range").Marcado, "o que pesa menos vem marcado; o igual aparece como igual");
            Confere(item("viewmodel", "Posição X").Igual && !item("viewmodel", "Posição no menu do jogo").Igual && item("viewmodel", "Posição no menu do jogo").Meu == "TV ou telão" && item("viewmodel", "Campo de visão (FOV)").Dele == "60", "posição pronta no menu: volta para a ajustável");
            Confere(!l.First(g => g.Id == "sensibilidade").Marcado && item("sensibilidade", "Sensibilidade").Dele.StartsWith("3 "), "sensibilidade convertida e desmarcada");

            Cs2Config.AbertoSimulado = true;
            Resultado r = ConfigPro.Aplica(l, p.Nome);
            Confere(!r.Ok && r.Mensagem.Contains("feche o CS2") && Tres(cs).SequenceEqual(antes) && Backup.Todos().Count == 0, "CS2 aberto: não grava nada");
            Cs2Config.AbertoSimulado = false;

            r = ConfigPro.Aplica(l, p.Nome);
            var v = Cs2Config.Le(cs.ArquivoVideo); var u = Cs2Config.Le(cs.ArquivoUsuario); var m = Cs2Config.Le(cs.ArquivoMaquina);
            Confere(r.Ok && r.Mensagem.Contains("mira, resolução, vídeo") && !r.Mensagem.Contains("sensibilidade"), "aplica o que está marcado: " + r.Mensagem);
            Confere(v["setting.defaultres"] == "1280" && v["setting.defaultresheight"] == "960" && v["setting.refreshrate_numerator"] == "320" && v["setting.aspectratiomode"] == "0" && v["setting.coop_fullscreen"] == "0", "resolução com a maior frequência");
            Confere(v["setting.msaa_samples"] == "0" && v["setting.r_csgo_cmaa_enable"] == "1" && v["setting.videocfg_shadow_quality"] == "0" && v["setting.r_texturefilteringquality"] == "3" && v["setting.videocfg_hdr_detail"] == "3", "vídeo: só o que estava marcado");
            Confere(u["cl_crosshair_length"] == "3" && u["cl_crosshairdot"] == "true" && u["cl_crosshair_drawoutline"] == "2" && u["cl_crosshair_screen_height"] == "960" && u["cl_crosshair_sniper_width"] == "2", "mira gravada no jeito do arquivo");
            Confere(u["name"] == "sensitivity" && u["sensitivity"] == "2.000000" && u["option_duck_method"] == "false", "o resto fica, até com nome de jogador igual a um campo");
            Confere(m["hud_scaling$3"] == "0.95" && m["cl_hud_color"] == "11" && m["cl_radar_always_centered"] == "false" && m["viewmodel_presetpos"] == "0" && m["r_player_visibility_mode"] == "1" && !m.ContainsKey("cl_radar_rotate"), "radar, interface e campo com sufixo");
            Confere(File.Exists(Path.Combine(Path.GetDirectoryName(cs.ArquivoUsuario), "cs2_user_convars_0_slot0.antes-do-sato_fps.txt")) && ConfigPro.TemVolta(), "guarda cópia dos arquivos");
            Confere(ConfigPro.Aplica(ConfigPro.Compara(p, cs, tela, 400).Where(g => g.Id != "video").ToList(), p.Nome).Mensagem.StartsWith("Nada para mudar"), "de novo: nada para mudar");

            // outro pro por cima, agora com tudo: a volta e para a config da pessoa, nao para a do primeiro
            p.Mira = Mira.DoCodigo(CodigoExemplo);
            p.Campos["cs2_viewmodel/viewmodel_fov"] = "54";
            l = ConfigPro.Compara(p, cs, tela, 800);
            foreach (GrupoPro g in l) { g.Marcado = true; foreach (ItemPro i in g.Itens) i.Marcado = true; }
            Confere(ConfigPro.Aplica(l, null).Ok, "segundo pro");
            v = Cs2Config.Le(cs.ArquivoVideo); u = Cs2Config.Le(cs.ArquivoUsuario);
            Confere(v["setting.msaa_samples"] == "8" && v["setting.r_csgo_cmaa_enable"] == "0" && u["sensitivity"] == "1.5" && u["zoom_sensitivity_ratio"] == "0.9" && u["viewmodel_fov"] == "54" && u["cl_crosshair_length"] == "5", "segundo pro: tudo aplicado");
            Cs2Config.AbertoSimulado = true;
            Confere(!ConfigPro.Volta().Ok && ConfigPro.TemVolta(), "CS2 aberto: não volta");
            Cs2Config.AbertoSimulado = false;
            Confere(ConfigPro.Volta().Ok && Tres(cs).SequenceEqual(antes) && Backup.Todos().Count == 0, "volta: os três arquivos idênticos aos de antes");

            // pelo Desfazer tudo, e com o jogo tendo tirado um campo no meio do caminho
            Confere(ConfigPro.Aplica(ConfigPro.Compara(p, cs, tela, 0), null).Ok, "aplicar de novo");
            File.WriteAllText(cs.ArquivoUsuario, File.ReadAllText(cs.ArquivoUsuario).Replace("\t\t\"viewmodel_offset_z\"\t\t\"-1.5\"\r\n", ""));
            Confere(Ajuste.DesfazerTudo(Catalogo.Busca).Ok && !File.ReadAllText(cs.ArquivoUsuario).Contains("viewmodel_offset_z") && Cs2Config.Le(cs.ArquivoUsuario)["cl_crosshair_length"] == "8", "desfazer tudo: volta o que ainda existe");
        }

        [Teste("config de um pro: o que nao serve neste PC")]
        static void TesteProNaoServe()
        {
            Cs2Info cs = Cs2DeTeste("pro2");
            Pro p = ConfigPro.Le(PaginaDoPro(MiraDoPro, VideoDoPro));
            Func<string, InfoMonitor, GrupoPro> res = (r, tela) =>
            {
                p.Campos["cs2_video_settings/resolution"] = r;
                return ConfigPro.Compara(p, cs, tela, 0).First(x => x.Id == "resolucao");
            };
            // 1280x960 fora da lista: o CS2 trocaria por 1280x1024, que e 5:4
            GrupoPro g = res("1280x960", FullHd);
            Confere(g.Motivo == null && g.Marcado && g.Itens[0].Dele == "1152x864" && g.Itens[1].Dele.StartsWith("200 Hz"), "fora da lista: usa a mais perto com a mesma proporção, na maior frequência dela");
            Confere(g.Nota.Contains("1280x960, que a sua placa não lista") && g.Nota.Contains("a 1152x864") && g.Nota.Contains("crie a 1280x960"), "e explica como ter a exata");
            string video = File.ReadAllText(cs.ArquivoVideo);
            File.WriteAllText(cs.ArquivoVideo, video.Replace("\"1920\"", "\"1440\""));
            g = res("1280x960", FullHd);
            Confere(!g.Itens.Any(i => i.Rotulo == "Resolução") && g.Nota.Contains("A sua 1440x1080 já tem a mesma proporção") && g.SeloIgual == "Mesma proporção", "a da pessoa já tem a proporção do pro: não mexe");
            File.WriteAllText(cs.ArquivoVideo, video.Replace("\"1920\"", "\"1280\"").Replace("\"1080\"", "\"960\""));
            Confere(res("1280x960", FullHd).Itens[0].Dele == "1152x864", "a da pessoa também está fora da lista: troca");
            File.WriteAllText(cs.ArquivoVideo, video);
            g = res("1440x1080", FullHd);
            Confere(g.Nota == null && g.Itens[0].Dele == "1440x1080" && g.Itens[1].Dele.StartsWith("240 Hz"), "da lista: aplica a do pro, sem explicação");
            // 4K num monitor Full HD
            g = res("3840x2160", FullHd);
            Confere(g.Nota.Contains("maior que o seu monitor (1920x1080)") && !g.Nota.Contains("crie") && !g.Itens.Any(i => i.Rotulo == "Resolução"), "4K em monitor Full HD: fica a da pessoa");
            Confere(res("3840x2160", Tela(3840, 2160, 60)).Itens[0].Dele == "3840x2160", "4K em monitor 4K: aplica");
            Confere(res("1280x960", Tela(1920, 1080, 60)).Motivo.Contains("crie a 1280x960") && res("3440x1440", FullHd).Motivo.Contains("maior que"), "nada com a mesma proporção: explica e não aplica");
            Confere(res("1280x960", new InfoMonitor()).Motivo != null, "sem ler o monitor: não aplica");
            Confere(ConfigPro.Compara(p, cs, FullHd, 0).First(x => x.Id == "sensibilidade").Motivo.Contains("DPI"), "sem o DPI não converte");

            // CS2 que nao abre desde antes de setembro: sem os campos novos
            File.WriteAllText(cs.ArquivoUsuario, "\"config\"\n{\n\t\"convars\"\n\t{\n\t\t\"cl_crosshairsize\"\t\t\"2\"\n\t\t\"cl_crosshairstyle\"\t\t\"4\"\n\t\t\"sensitivity\"\t\t\"1\"\n\t}\n}\n");
            g = ConfigPro.Compara(p, cs, FullHd, 0).First(x => x.Id == "mira");
            Confere(g.Motivo == ConfigPro.SemArquivo && g.Itens.Count == 0, "arquivo sem a mira nova: pede para abrir o jogo");
            var nada = new Cs2Info { ArquivoVideo = cs.ArquivoVideo };
            Confere(ConfigPro.Compara(p, nada, FullHd, 400).Where(x => x.Id != "video" && x.Id != "resolucao").All(x => x.Motivo == ConfigPro.SemArquivo), "sem os arquivos: cada grupo explica");

            // texto feito para escapar das aspas e criar outra linha no arquivo do jogo
            string mau = PaginaDoPro(MiraDoPro.Replace("<td>200</td>", "<td>200&quot;&#10;&quot;x&quot; &quot;1</td>"), VideoDoPro.Replace("<td>Low</td>", "<td>0&quot;&#13;&#10;&quot;x&quot; &quot;1</td>"))
                .Replace("<td>60</td>", "<td>60&quot;&#10;&quot;x&quot; &quot;1</td>").Replace("<td>1.5</td>", "<td>1.5&quot;&#10;</td>").Replace("<td>1280x960</td>", "<td>1280x960&quot;&#10;&quot;x</td>");
            cs = Cs2DeTeste("pro4");
            p = ConfigPro.Le(mau);
            var l = ConfigPro.Compara(p, cs, FullHd, 400);
            Confere(p.Mira == null && p.NaoEntendi.Count == 4 && !l.Any(x => x.Id == "resolucao" || x.Id == "sensibilidade" && x.Itens.Any(i => i.Rotulo == "Sensibilidade")), "valor com aspas e quebra de linha: fica de fora");
            foreach (GrupoPro x in l) { x.Marcado = true; foreach (ItemPro i in x.Itens) i.Marcado = true; }
            Confere(ConfigPro.Aplica(l, null).Ok && !new[] { cs.ArquivoVideo, cs.ArquivoUsuario, cs.ArquivoMaquina }.Any(f => File.ReadAllText(f).Contains("\"x\"")), "e nada dele chega aos arquivos");

            // so um codigo de mira colado
            var so = new Pro { Mira = Mira.DoCodigo(CodigoExemplo) };
            Confere(string.Join(",", ConfigPro.Compara(so, Cs2DeTeste("pro3"), FullHd, 400).Select(x => x.Id)) == "mira", "código colado: só a mira");
        }
    }
}
