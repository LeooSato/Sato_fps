using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Sato_fps
{
    public static partial class Testes
    {
        static void Escreve(string arquivo, string texto)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(arquivo));
            File.WriteAllText(arquivo, texto, new UTF8Encoding(false));
        }

        // Pastas de mentira com os mesmos arquivos que cada launcher deixa
        [Teste("biblioteca: Steam, Riot, Epic, EA e atalhos")]
        static void TesteBiblioteca()
        {
            string raiz = Path.Combine(pasta, "biblioteca");
            string steam = Path.Combine(raiz, "Steam"), outro = Path.Combine(raiz, @"D\SteamLibrary");
            Func<string, string, string, int, string> acf = (id, nome, dir, estado) =>
                "\"AppState\"\n{\n\t\"appid\"\t\t\"" + id + "\"\n\t\"name\"\t\t\"" + nome + "\"\n\t\"StateFlags\"\t\t\"" + estado + "\"\n\t\"installdir\"\t\t\"" + dir + "\"\n}\n";
            Escreve(Path.Combine(steam, @"steamapps\libraryfolders.vdf"), "\"libraryfolders\"\n{\n\"0\"\n{\n\"path\"\t\t\"" + steam.Replace("\\", "\\\\") + "\"\n}\n\"1\"\n{\n\"path\"\t\t\"" + outro.Replace("\\", "\\\\") + "\"\n}\n}");
            Escreve(Path.Combine(steam, @"steamapps\appmanifest_730.acf"), acf("730", "Counter-Strike 2", "CSGO", 4));
            Escreve(Path.Combine(steam, @"steamapps\appmanifest_228980.acf"), acf("228980", "Steamworks Common Redistributables", "Shared", 4));
            Escreve(Path.Combine(steam, @"steamapps\appmanifest_10.acf"), acf("10", "Baixando ainda", "Baixando", 1026));
            Escreve(Path.Combine(steam, @"steamapps\appmanifest_20.acf"), acf("20", "Sem pasta", "Sumiu", 4));
            Escreve(Path.Combine(outro, @"steamapps\appmanifest_4080220.acf"), acf("4080220", "EA SPORTS FC\u2122  27", "FC 27", 6));
            Escreve(Path.Combine(outro, @"steamapps\appmanifest_30.acf"), acf("30", "Proton 9.0", "Proton", 4));
            foreach (string d in new[] { @"Steam\steamapps\common\CSGO", @"Steam\steamapps\common\Shared", @"Steam\steamapps\common\Baixando", @"D\SteamLibrary\steamapps\common\FC 27", @"D\SteamLibrary\steamapps\common\Proton" })
                Directory.CreateDirectory(Path.Combine(raiz, d));
            var l = Biblioteca.Steam(steam);
            Confere(l.Count == 2 && l.Any(j => j.Id == "steam-730" && j.Painel == "cs2"), "Steam: so os jogos instalados (" + string.Join(", ", l.Select(j => j.Nome)) + ")");
            Confere(l.Any(j => j.Nome == "EA SPORTS FC 27" && j.Pasta.StartsWith(outro) && j.Url == "steam://rungameid/4080220"), "Steam: biblioteca em outro disco e nome sem o simbolo de marca");
            Confere(Biblioteca.Steam(Path.Combine(raiz, "nao-existe")).Count == 0, "sem Steam: lista vazia");

            string riot = Path.Combine(raiz, "Riot Games"), lol = Path.Combine(raiz, @"C\Riot Games\League of Legends"), va = Path.Combine(raiz, @"C\Riot Games\VALORANT\live");
            Directory.CreateDirectory(lol); Directory.CreateDirectory(va);
            Escreve(Path.Combine(lol, "LeagueClient.exe"), "x"); Escreve(Path.Combine(raiz, "RiotClientServices.exe"), "x");
            Escreve(Path.Combine(riot, "RiotClientInstalls.json"), "{\"rc_default\": \"" + Path.Combine(raiz, "RiotClientServices.exe").Replace('\\', '/') + "\"}");
            Escreve(Path.Combine(riot, @"Metadata\league_of_legends.live\league_of_legends.live.product_settings.yaml"), "product_install_full_path: \"" + lol.Replace('\\', '/') + "\"\n");
            Escreve(Path.Combine(riot, @"Metadata\valorant.live\valorant.live.product_settings.yaml"), "product_install_full_path: \"" + va.Replace('\\', '/') + "\"\n");
            Escreve(Path.Combine(riot, @"Metadata\lion.live\lion.live.product_settings.yaml"), "product_install_root: \"\"\n");
            l = Biblioteca.Riot(riot);
            Confere(l.Count == 2, "Riot: so o que esta instalado (" + l.Count + ")");
            var jl = l.FirstOrDefault(j => j.Id == "riot-league_of_legends");
            Confere(jl != null && jl.Painel == "lol" && jl.Argumentos == "--launch-product=league_of_legends --launch-patchline=live" && jl.Icone.EndsWith("LeagueClient.exe"), "Riot: LoL");
            var jv = l.FirstOrDefault(j => j.Id == "riot-valorant");
            Confere(jv != null && jv.Pasta.EndsWith("VALORANT"), "Riot: a raiz do Valorant e a pasta de cima da live");

            string epic = Path.Combine(raiz, "epic"), jogoEpic = Path.Combine(raiz, "Fortnite");
            Directory.CreateDirectory(jogoEpic);
            Func<string, string, string, string, string> item = (app, nome, principal, incompleto) =>
                "{\"AppName\":\"" + app + "\",\"DisplayName\":\"" + nome + "\",\"InstallLocation\":\"" + jogoEpic.Replace("\\", "\\\\") + "\",\"CatalogNamespace\":\"fn\",\"CatalogItemId\":\"abc\",\"MainGameAppName\":\"" + principal + "\",\"bIsIncompleteInstall\":" + incompleto + ",\"LaunchExecutable\":\"Game/x.exe\"}";
            Escreve(Path.Combine(epic, "a.item"), item("Fortnite", "Fortnite", "Fortnite", "false"));
            Escreve(Path.Combine(epic, "b.item"), item("DLC1", "Pacote", "Fortnite", "false"));
            Escreve(Path.Combine(epic, "c.item"), item("Outro", "Pela metade", "Outro", "true"));
            Escreve(Path.Combine(epic, "d.item"), "{ estragado");
            l = Biblioteca.Epic(epic);
            Confere(l.Count == 1 && l[0].Url == "com.epicgames.launcher://apps/fn%3Aabc%3AFortnite?action=launch&silent=true", "Epic: jogo, sem DLC, incompleto e arquivo estragado");

            string ea = Path.Combine(raiz, @"EA Games\Jogo");
            Escreve(Path.Combine(ea, "lanca.exe"), "x"); Escreve(Path.Combine(ea, "Jogo.exe"), "xxxxx"); Escreve(Path.Combine(ea, "Teste.exe"), "x");
            Escreve(Path.Combine(ea, @"__Installer\installerdata.xml"), "<?xml version=\"1.0\"?><DiPManifest><contentIDs><contentID>123</contentID></contentIDs><gameTitles><gameTitle locale=\"en_US\">The Game\u2122</gameTitle><gameTitle locale=\"pt_BR\">O Jogo\u2122</gameTitle></gameTitles><runtime>" +
                "<launcher><filePath>[HKEY_LOCAL_MACHINE\\SOFTWARE\\X\\Install Dir]Teste.exe</filePath><trial>1</trial></launcher><launcher><filePath>[HKEY_LOCAL_MACHINE\\SOFTWARE\\X\\Install Dir]lanca.exe</filePath><trial>0</trial></launcher></runtime></DiPManifest>");
            l = Biblioteca.Ea(new[] { ea, ea + "\\", Path.Combine(raiz, "vazia") });
            Confere(l.Count == 1 && l[0].Nome == "O Jogo" && l[0].Exe.EndsWith("lanca.exe") && l[0].Icone.EndsWith("Jogo.exe") && l[0].Id == "ea-123", "EA: titulo em portugues e o .exe que nao e o teste");

            // atalho na area de trabalho (numa pasta de teste), com nome que nem todo Windows aceita
            var alvo = new JogoInstalado { Id = "steam-9", Nome = "Jogo: 日本 / teste", Pasta = ea, Icone = Path.Combine(ea, "Jogo.exe") };
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            string arq = Biblioteca.CriaAtalho(alvo, exe, pasta);
            Confere(File.Exists(arq) && Path.GetFileName(arq) == "Jogo 日本  teste no hard.lnk", "atalho criado: " + Path.GetFileName(arq));
            string[] lido = Sistema.LeAtalho(arq);
            Confere(string.Equals(lido[0], exe, StringComparison.OrdinalIgnoreCase) && lido[1] == "--jogar steam-9", "atalho abre o app com --jogar: " + lido[1]);
        }

        const string RegistroLol =
            "000000.012| ALWAYS| Logging started at 2026-12-20T23:18:33.337\r\n" +
            "000001.191| ALWAYS|   CFG| Build Version: Version 16.24.846.9498 (Dec 10 2026/14:10:48) [PUBLIC] <Releases/16.24> ChangeList: 1\r\n" +
            "000001.263| ALWAYS| rr3dRenderLayer::InitDevice(XRes = 1920, YRes = 1080, BPP = 32) PresentMode: Borderless enter\r\n" +
            "000600.000| ALWAYS| Average Frame Time:    5.00\r\n000600.000| ALWAYS| Average FPS:           200.00 fps\r\n000600.000| ALWAYS| StdDev Frame Time:     1.44\r\n" +
            "000600.000| ALWAYS| Max Frame Time:        90.03\r\n000600.000| ALWAYS| Ave GPU Frame Time:    2.73\r\n000600.000| ALWAYS| StdDev GPU Frame Time: 0.45\r\n000600.000| ALWAYS| Max GPU Frame Time:    7.23\r\n" +
            "000600.000| ALWAYS| GPU Time Histogram:    [1,0,9,9,9,0,0,0,0,0,0,0,0,0]\r\n" +
            "000600.000| ALWAYS| Histogram Buckets:     [0.0,1.0,2.0,5.0,7.5,10.0,18.0,35.0,50.0,75.0,100.0,500.0,1000.0,340282346638528859811704183484516925440.0]\r\n" +
            "000600.000| ALWAYS| Frame Time Histogram:  [0,0,0,60000,50000,900,80,20,15,3,2,0,0,0]\r\n";

        [Teste("LoL: partidas, comparacao e game.cfg")]
        static void TesteLol()
        {
            PartidaLol p = Lol.LePartida(RegistroLol, "game.time,network.packets_lost,network.packets_received,network.rtt_average,network.rtt_jitter,network.status\n" +
                "1,0,0,0,0,Connecting\n10,0,100,0.004,0.001,Connected\n20,1,200,0.008,0.002,Connected\n30,0,300,0.006,0.001,Connected\n");
            Confere(p != null && p.Fps == 200 && p.Oscilacao == 1.44 && p.Pior == 90.03 && p.PlacaMs == 2.73, "LoL: FPS, oscilacao, pior quadro e placa");
            Confere(p.Patch == "16.24" && p.Tela == "Sem borda" && p.Largura == 1920, "LoL: patch, tela e resolucao");
            Confere(p.Segundos == 600 && Math.Abs(p.Travadas - 2.0) < 1e-9, "LoL: 20 quadros acima de 35 ms em 10 min = 2 por minuto (" + p.Travadas + ")");
            Confere(Math.Abs(p.Ping - 6) < 1e-9 && p.Perdidos == 1 && p.Recebidos == 600, "LoL: ping mediano e pacotes so com a partida conectada");
            Confere(p.Limite == "processador", "LoL: placa com 2,7 de 5 ms: quem limita e o processador");
            Confere(Lol.LePartida(RegistroLol.Replace("Average FPS", "x"), null) == null, "LoL: partida sem o resumo final e pulada");

            Func<double, string, string, PartidaLol> n = (fps, patch, tela) => new PartidaLol { Fps = fps, Patch = patch, Tela = tela, Largura = 1920, Altura = 1080, Travadas = 1 };
            var a = Lol.Resume(new List<PartidaLol> { n(120, "16.23", "Tela cheia"), n(130, "16.23", "Tela cheia"), n(500, "16.23", "Tela cheia") });
            var b = Lol.Resume(new List<PartidaLol> { n(180, "16.24", "Sem borda"), n(190, "16.24", "Sem borda") });
            Confere(a.Fps == 130 && b.Fps == 185, "LoL: compara pela mediana");
            var mudou = Lol.MudouJunto(a, b);
            Confere(mudou.Count == 2 && mudou[0] == "patch: 16.23 → 16.24", "LoL: avisa o que mudou junto (" + string.Join("; ", mudou) + ")");
            Confere(Lol.MudouJunto(a, a).Count == 0, "LoL: mesmo periodo, nada mudou");

            // modo hard as 20:00: conta a partida das 21:00, a das 23:20 (mesma sessao, sem pausa longa) e nao a do dia seguinte
            var dia = new DateTime(2026, 12, 20);
            Func<double, PartidaLol> as_ = h => new PartidaLol { Quando = dia.AddHours(h), Segundos = 1800, Fps = 100, Patch = "1" };
            var seq = new List<PartidaLol> { as_(19), as_(21), as_(21.6), as_(22.4), as_(23.33), as_(26), as_(40) };
            var com = Lol.ComHard(seq, new List<DateTime> { dia.AddHours(20) });
            Confere(com.Count == 4 && !com.Contains(seq[0]) && com.Contains(seq[4]) && !com.Contains(seq[5]), "LoL: sessao depois do modo hard (" + com.Count + ")");
            Confere(Lol.Divide("hard", seq, new List<DateTime> { dia.AddHours(20) }).A.Count == 3 && Lol.Divide("patch", seq, new List<DateTime>()) == null, "LoL: sem 3 partidas de cada lado nao compara");
            Dados.Pasta = pasta;
            File.WriteAllText(Dados.Arquivo("acoes.log"), "2026-12-20 20:00:00 | modo-hard | cs2 | 3 programas fechados\r\n2026-12-20 21:00:00 | modo-jogo | fim | modo-hard |\r\nlixo\r\n");
            Confere(ModoHard.Usos().Count == 1 && ModoHard.Usos()[0] == dia.AddHours(20), "modo hard: usos lidos do registro");

            // instalacao de mentira + ajuste numa copia do game.cfg
            string raiz = Path.Combine(pasta, "lol"), jogo = Path.Combine(raiz, "League of Legends"), cfg = Path.Combine(jogo, @"Config\game.cfg");
            Escreve(Path.Combine(raiz, @"Riot\Metadata\league_of_legends.live\league_of_legends.live.product_settings.yaml"), "product_install_full_path: \"" + jogo.Replace('\\', '/') + "\"\n");
            string original = "[General]\r\nWindowMode=2\r\nWaitForVerticalSync=1\r\n\r\n[Performance]\r\nFrameCapType=2\r\nShadowQuality=2\r\n\r\n[TFT]\r\nX=1\r\n";
            Escreve(cfg, original);
            string dir = Path.Combine(jogo, @"Logs\GameLogs\2026-12-20T23-18-33");
            Escreve(Path.Combine(dir, "2026-12-20T23-18-33_r3dlog.txt"), RegistroLol);
            Escreve(Path.Combine(jogo, @"Logs\GameLogs\lixo\lixo_r3dlog.txt"), RegistroLol);
            LolInfo i = Lol.Acha(Path.Combine(raiz, "Riot"));
            Confere(i.Instalado && i.Cfg == cfg && Lol.Partidas(i).Count == 1 && Lol.Partidas(i)[0].Quando == new DateTime(2026, 12, 20, 23, 18, 33), "LoL: acha a pasta e le as partidas pela data");
            Confere(!Lol.Acha(Path.Combine(raiz, "nada")).Instalado, "sem LoL: nao inventa");
            if (OpIni.AlgumAberto(Lol.Processo + "|" + Lol.Clientes)) { Console.WriteLine("  (LoL aberto: parte do teste foi pulada)"); return; }
            foreach (Ajuste aj in Lol.Ajustes(i, 320))
            {
                Confere(aj.Le().Estado == Estado.Disponivel, aj.Id + ": disponivel");
                Confere(aj.Aplicar().Ok && aj.Le().Estado == Estado.Ativo, aj.Id + ": aplicado");
            }
            string depois = File.ReadAllText(cfg);
            Confere(depois == original.Replace("FrameCapType=2", "FrameCapType=10").Replace("VerticalSync=1", "VerticalSync=0"), "LoL: so as duas linhas mudam");
            foreach (Ajuste aj in Lol.Ajustes(i, 320)) Confere(aj.Desfazer().Ok, aj.Id + ": desfeito");
            Confere(File.ReadAllText(cfg) == original, "LoL: volta igual ao que era");
            Confere(Lol.Ajustes(i, 144)[0].Le().Estado == Estado.NaoSeAplica, "LoL: limite de 240 num monitor de 144 Hz nao precisa mudar");
        }

        [Teste("modo hard: agrupar, launchers extras e fechar rapido")]
        static void TesteModoHardNovo()
        {
            // os tres programas do LoL sao um jogo so
            string r = @"C:\Riot Games\League of Legends\";
            var l = ModoHard.Agrupa(new[] {
                new JogoAberto { Processo = "LeagueClient", Caminho = r + "LeagueClient.exe", Pontos = 60, Nome = "a" },
                new JogoAberto { Processo = "League of Legends", Caminho = r + @"Game\League of Legends.exe", Pontos = 160, Nome = "b" },
                new JogoAberto { Processo = "LeagueClientUx", Caminho = r + "LeagueClientUx.exe", Pontos = 60, Nome = "c" },
                new JogoAberto { Processo = "javaw", Caminho = @"C:\Java\bin\javaw.exe", Pontos = 0, Nome = "Minecraft" } });
            Confere(l.Count == 2 && l[0].Processo == "League of Legends" && l[1].Processo == "javaw", "modo hard: LoL, cliente e UX viram um jogo (" + l.Count + ")");

            // jogo da EA comprado na Steam: o app da EA tambem fica
            string ea = Path.Combine(pasta, @"steamapps\common\Jogo EA"), ubi = Path.Combine(pasta, @"steamapps\common\Jogo Ubi");
            Escreve(Path.Combine(ea, @"__Installer\installerdata.xml"), "<x/>"); Escreve(Path.Combine(ubi, "uplay_r2_loader64.dll"), "x");
            Confere(ModoHard.LaunchersExtras(ea).Contains("EADesktop") && !ModoHard.LaunchersExtras(ea).Contains("upc"), "modo hard: jogo da EA na Steam mantem o app da EA");
            Confere(ModoHard.LaunchersExtras(ubi).Contains("upc"), "modo hard: jogo da Ubisoft na Steam mantem o Ubisoft Connect");
            Confere(ModoHard.LaunchersExtras(pasta).Count == 0, "modo hard: jogo comum nao segura outros launchers");

            // escolha por jogo, guardada
            Config.Atual.DefineManter("steam-1", "Spotify", true); Config.Atual.DefineManter("steam-1", "spotify", true); Config.Atual.DefineManter("steam-2", "OBS", true);
            Config.Salva(); Config.Esquece();
            Confere(Config.Atual.ManterNo("steam-1").Count == 1 && Config.Atual.ManterNo("steam-2")[0] == "OBS" && Config.Atual.ManterNo("steam-3").Count == 0, "modo hard: o que fica e guardado por jogo");
            Config.Atual.DefineManter("steam-1", "SPOTIFY", false); Config.Atual.DefineManter("steam-2", "OBS", false);
            Confere(Config.Atual.HardManter.Count == 0, "modo hard: desmarcar apaga a escolha");

            // fechar de verdade, so em programas que este teste abriu: um sem janela morre na hora
            Process p = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
            var c = new Candidato { Nome = "ping", Pids = new List<int> { p.Id } };
            var relogio = Stopwatch.StartNew();
            int forcados = ModoJogo.FechaProgramas(new List<Candidato> { c });
            relogio.Stop();
            Confere(p.WaitForExit(3000) && forcados == 0 && relogio.ElapsedMilliseconds < 1500, "modo hard: programa sem janela fecha sem esperar 5 s (" + relogio.ElapsedMilliseconds + " ms)");
            p.Dispose();
            Confere(ModoJogo.Bate("TabTip", new[] { "TabTip" }) && !ModoHard.ParaFechar(null, false, new List<string>()).Any(x => x.Nome == "TabTip" || x.Nome == "WindowsPackageManagerServer"), "modo hard: teclado do Windows e winget ficam");
        }
    }
}
