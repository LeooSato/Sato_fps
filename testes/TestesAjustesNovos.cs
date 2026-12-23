using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace Sato_fps
{
    public static partial class Testes
    {
        const string Acessibilidade = @"Control Panel\Accessibility\";
        const string PastaAppPaths = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\";
        const string PlacaRede = ClasseRedeTeste + @"\0000";
        const string ClasseRedeTeste = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
        const string PreferenciasGpu = @"Software\Microsoft\DirectX\UserGpuPreferences";
        const string PacotesTeste = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages\";

        static void Texto(Raiz r, string caminho, string nome, string valor) { Registro.Grava(r, caminho, nome, valor, RegistryValueKind.String); }

        // O que os ajustes novos procuram para saber se servem: navegadores, widgets, teclas e placa de rede
        static void PreparaAjustesNovos()
        {
            string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;      // qualquer arquivo que exista
            Texto(Raiz.HKLM, PastaAppPaths + "msedge.exe", "", exe);
            Texto(Raiz.HKLM, PastaAppPaths + "chrome.exe", "", exe);
            Registro.Cria(Raiz.HKCU, PacotesTeste + "MicrosoftWindows.Client.WebExperience_526.1.2.0_x64__cw5n1h2txyewy").Dispose();
            Texto(Raiz.HKCU, Acessibilidade + "StickyKeys", "Flags", "510");
            Texto(Raiz.HKCU, Acessibilidade + "Keyboard Response", "Flags", "126");
            Texto(Raiz.HKCU, Acessibilidade + "ToggleKeys", "Flags", "62");
            Placa("0000", 6, 4, "*EEE=1", "EnableGreenEthernet=1", "PowerSavingMode=1", "GigaLite=1", "*WakeOnMagicPacket=1");
        }

        static void Placa(string sub, int tipo, int marcas, params string[] valores)
        {
            string k = ClasseRedeTeste + "\\" + sub;
            Texto(Raiz.HKLM, k, "NetCfgInstanceId", "{AAAAAAAA-0000-0000-0000-00000000" + sub + "}");
            Registro.Grava(Raiz.HKLM, k, "*IfType", tipo, RegistryValueKind.DWord);
            Registro.Grava(Raiz.HKLM, k, "Characteristics", marcas, RegistryValueKind.DWord);
            foreach (string v in valores) Texto(Raiz.HKLM, k, v.Split('=')[0], v.Split('=')[1]);
        }

        static string Flags(string recurso) { return Registro.LeTexto(Raiz.HKCU, Acessibilidade + recurso, "Flags"); }

        [Teste("teclas de aderencia: so o bit do atalho")]
        static void TesteTeclas()
        {
            Ajuste a = Catalogo.Busca("teclas-aderencia");
            var antes = Retrato();
            Confere(a.Le().Estado == Estado.Disponivel, "teclas: disponível com o atalho ligado");
            Confere(a.Aplicar().Ok && Flags("StickyKeys") == "506" && Flags("Keyboard Response") == "122" && Flags("ToggleKeys") == "58", "teclas: 510, 126 e 62 viram 506, 122 e 58");
            Confere(a.Desfazer().Ok && Igual(antes, Retrato(), "teclas"), "teclas: tudo igual a antes");

            // opcoes que a pessoa mudou ficam: sem som (0x10), sem trava (0x80) e um bit que o app nao conhece
            Texto(Raiz.HKCU, Acessibilidade + "StickyKeys", "Flags", (0x1000 | 510 & ~0x10 & ~0x80).ToString());
            antes = Retrato();
            Confere(a.Aplicar().Ok && Flags("StickyKeys") == (0x1000 | 506 & ~0x10 & ~0x80).ToString(), "teclas: os outros bits continuam");
            Confere(a.Desfazer().Ok && Igual(antes, Retrato(), "teclas (bits)"), "teclas: bits extras voltam iguais");

            // ligou o recurso depois de aplicar: desfazer devolve o atalho e nao desliga o recurso
            Texto(Raiz.HKCU, Acessibilidade + "StickyKeys", "Flags", "510");
            Confere(a.Aplicar().Ok, "teclas: aplicar de novo");
            Texto(Raiz.HKCU, Acessibilidade + "StickyKeys", "Flags", "507");
            Confere(a.Le().Estado == Estado.Ativo, "teclas: continua Ativo e com Desfazer");
            Confere(a.Desfazer().Ok && Flags("StickyKeys") == "511" && Flags("ToggleKeys") == "62", "teclas: desfazer não desliga o que a pessoa ligou depois");

            // quem usa o recurso: nao mexe e explica
            foreach (string r in new[] { "StickyKeys", "Keyboard Response", "ToggleKeys" })
            {
                PreparaAjustesNovos();
                Texto(Raiz.HKCU, Acessibilidade + r, "Flags", (int.Parse(Flags(r)) | 1).ToString());
                Situacao s = a.Le();
                Confere(s.Estado == Estado.NaoSeAplica && s.Motivo.Contains("você usa as Teclas"), "teclas: não mexe em quem usa " + r);
                Confere(!a.Aplicar().Ok && (int.Parse(Flags(r)) & 4) != 0, "teclas: aplicar recusa com " + r + " em uso");
            }

            // sem o valor no registro: o Windows usa o padrao, com o atalho ligado
            Registry.CurrentUser.DeleteSubKeyTree(RaizTeste + @"\HKCU\Control Panel\Accessibility");
            antes = Retrato();
            Confere(a.Le().Estado == Estado.Disponivel && a.Aplicar().Ok && Flags("StickyKeys") == "506", "teclas: valor que não existia");
            Confere(a.Desfazer().Ok && Igual(antes, Retrato(), "teclas (ausente)"), "teclas: valor que não existia some de novo");
            PreparaAjustesNovos();
        }

        [Teste("Edge e Chrome: so o navegador instalado")]
        static void TesteNavegadores()
        {
            const string edge = @"SOFTWARE\Policies\Microsoft\Edge", chrome = @"SOFTWARE\Policies\Google\Chrome";
            Ajuste a = Catalogo.Busca("navegadores-fundo");
            Registro.Grava(Raiz.HKLM, edge, "HideFirstRunExperience", 1, RegistryValueKind.DWord);
            Registro.Grava(Raiz.HKLM, edge, "BackgroundModeEnabled", 1, RegistryValueKind.DWord);
            var antes = Retrato();
            Confere(a.Ops().Count == 3 && a.Aplicar().Ok, "navegadores: aplicar nos dois");
            Confere(Registro.LeInt(Raiz.HKLM, edge, "StartupBoostEnabled") == 0 && Registro.LeInt(Raiz.HKLM, edge, "BackgroundModeEnabled") == 0 &&
                    Registro.LeInt(Raiz.HKLM, chrome, "BackgroundModeEnabled") == 0, "navegadores: as três regras em 0");
            Confere(Registro.LeInt(Raiz.HKLM, edge, "HideFirstRunExperience") == 1, "navegadores: outra regra do Edge fica");
            Confere(a.Desfazer().Ok && Igual(antes, Retrato(), "navegadores"), "navegadores: regra que já existia volta");

            Texto(Raiz.HKLM, PastaAppPaths + "chrome.exe", "", @"C:\nao\existe\chrome.exe");
            Confere(a.Ops().Count == 2 && a.Ops().All(o => o.Descricao.StartsWith("Edge: ")), "navegadores: Chrome desinstalado fica de fora");
            Texto(Raiz.HKLM, PastaAppPaths + "msedge.exe", "", "");
            Confere(a.Le().Estado == Estado.NaoSeAplica, "navegadores: sem nenhum dos dois não se aplica");
            Registro.Apaga(Raiz.HKLM, edge, "HideFirstRunExperience"); Registro.Apaga(Raiz.HKLM, edge, "BackgroundModeEnabled");
            PreparaAjustesNovos();
        }

        [Teste("widgets e pesquisa: Windows 10 e 11")]
        static void TesteWidgets()
        {
            const string dsh = @"SOFTWARE\Policies\Microsoft\Dsh", feeds = @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds";
            Confere(Catalogo.Busca("widgets").Aplicar().Ok && Registro.LeInt(Raiz.HKLM, dsh, "AllowNewsAndInterests") == 0 && Registro.Le(Raiz.HKLM, feeds, "EnableFeeds") == null, "widgets: regra do Windows 11");
            Confere(Catalogo.Busca("widgets").Desfazer().Ok && !Registro.ChaveExiste(Raiz.HKLM, dsh), "widgets: desfazer no Windows 11");
            Registry.CurrentUser.DeleteSubKeyTree(RaizTeste + @"\HKCU\" + PacotesTeste + "MicrosoftWindows.Client.WebExperience_526.1.2.0_x64__cw5n1h2txyewy");
            Confere(Catalogo.Busca("widgets").Le().Estado == Estado.NaoSeAplica, "widgets: desinstalados, não se aplica");
            try
            {
                Sistema.Build = 19045; Catalogo.Recarrega();
                Confere(Catalogo.Busca("widgets").Aplicar().Ok && Registro.LeInt(Raiz.HKLM, feeds, "EnableFeeds") == 0 && Registro.Le(Raiz.HKLM, dsh, "AllowNewsAndInterests") == null, "widgets: regra do Windows 10");
                Confere(Catalogo.Busca("widgets").Desfazer().Ok && !Registro.ChaveExiste(Raiz.HKLM, feeds), "widgets: desfazer no Windows 10");
                Sistema.Build = 17763; Catalogo.Recarrega();
                Confere(Catalogo.Busca("widgets").Le().Estado == Estado.NaoSeAplica && Catalogo.Busca("pesquisa-internet").Le().Estado == Estado.NaoSeAplica, "Windows 10 antigo: widgets e pesquisa não se aplicam");
            }
            finally { Sistema.Build = 26300; PreparaAjustesNovos(); Catalogo.Recarrega(); }

            Ajuste p = Catalogo.Busca("pesquisa-internet");
            Confere(p.Aplicar().Ok && Registro.LeInt(Raiz.HKCU, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions") == 1 &&
                    Registro.LeInt(Raiz.HKLM, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "EnableDynamicContentInWSB") == 0, "pesquisa: as duas regras");
            Confere(p.Desfazer().Ok, "pesquisa: desfazer");
        }

        [Teste("economia da placa de rede: so o que a placa ja tem")]
        static void TesteRedeEconomia()
        {
            Placa("0001", 71, 4, "PowerSavingMode=1");                     // Wi-Fi
            Placa("0002", 6, 0x29, "*EEE=1");                              // virtual
            Placa("0003", 6, 4, "*EEE=2");                                 // so aceita 1 e 2
            foreach (string v in new[] { "1", "2" }) Texto(Raiz.HKLM, ClasseRedeTeste + @"\0003\Ndi\Params\*EEE\Enum", v, "modo " + v);
            Registro.Apaga(Raiz.HKLM, PlacaRede, "GigaLite");
            Texto(Raiz.HKLM, PlacaRede, "PowerSavingMode", "0");
            var antes = Retrato();
            Ajuste a = Catalogo.Busca("rede-economia");
            Confere(a.Ops().Count == 3 && a.Ops().All(o => o.Alvo.Contains(@"\0000|")), "rede: só a placa com cabo e só o que existe (" + a.Ops().Count + ")");
            Confere(a.Confirmar != null && a.Confirmar.Contains("cai por alguns segundos"), "rede: avisa que a internet cai");
            Confere(a.Aplicar().Ok, "rede: aplicar");
            Confere(Registro.LeTexto(Raiz.HKLM, PlacaRede, "*EEE") == "0" && Registro.LeTexto(Raiz.HKLM, PlacaRede, "EnableGreenEthernet") == "0" && Registro.Le(Raiz.HKLM, PlacaRede, "GigaLite") == null, "rede: zera sem criar nada");
            Confere(Registro.LeTexto(Raiz.HKLM, PlacaRede, "*WakeOnMagicPacket") == "1" && Registro.LeTexto(Raiz.HKLM, ClasseRedeTeste + @"\0003", "*EEE") == "2", "rede: não toca no resto");
            Confere(a.Desfazer().Ok && Igual(antes, Retrato(), "rede"), "rede: os valores de antes voltam");
            foreach (string s in new[] { "0001", "0002", "0003" }) Registry.CurrentUser.DeleteSubKeyTree(RaizTeste + @"\HKLM\" + ClasseRedeTeste + "\\" + s);
            foreach (string n in new[] { "*EEE", "EnableGreenEthernet", "PowerSavingMode" }) Registro.Apaga(Raiz.HKLM, PlacaRede, n);
            Confere(a.Le().Estado == Estado.NaoSeAplica, "rede: placa sem as opções não se aplica");
            PreparaAjustesNovos();
        }

        [Teste("MPO: um valor ate o 23H2, dois do 24H2 em diante")]
        static void TesteMpo()
        {
            try
            {
                Ajuste a = Catalogo.Busca("mpo");
                Confere(a.Ops().Count == 2 && a.Prova == "Pode piorar" && a.Confirmar != null && a.PedeReinicio, "mpo: dois valores, pergunta antes e pede reiniciar");
                Confere(a.Aplicar().Ok && Registro.LeInt(Raiz.HKLM, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode") == 5 &&
                        Registro.LeInt(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "DisableOverlays") == 1, "mpo: valores certos");
                Confere(a.Desfazer().Ok && Registro.Le(Raiz.HKLM, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode") == null, "mpo: desfazer apaga");
                Sistema.Build = 22631;
                Confere(a.Ops().Count == 1, "mpo: no 23H2 só o OverlayTestMode");
            }
            finally { Sistema.Build = 26300; }
        }

        static void Exe(string arquivo, int bytes) { Directory.CreateDirectory(Path.GetDirectoryName(arquivo)); File.WriteAllBytes(arquivo, new byte[bytes]); }

        [Teste("placa certa por jogo: notebook com duas placas")]
        static void TestePlacaPorJogo()
        {
            string steam = Path.Combine(pasta, "steam-placa"), comum = Path.Combine(steam, @"steamapps\common");
            Func<string, string, string> jogo = (id, dir) =>
            {
                Directory.CreateDirectory(Path.Combine(comum, dir));
                File.WriteAllText(Path.Combine(steam, @"steamapps\appmanifest_" + id + ".acf"),
                    "\"AppState\"\n{\n\t\"appid\"\t\t\"" + id + "\"\n\t\"name\"\t\t\"" + dir + "\"\n\t\"StateFlags\"\t\t\"4\"\n\t\"installdir\"\t\t\"" + dir + "\"\n}\n");
                return Path.Combine(comum, dir);
            };
            string unreal = jogo("90001", "Jogo Unreal"), unity = jogo("90002", "Jogo Unity"), fundo = jogo("90003", "Jogo Fundo"), semExe = jogo("90004", "So Musica");
            Exe(Path.Combine(unreal, "JogoUnreal.exe"), 10);
            Exe(Path.Combine(unreal, @"JogoUnreal\Binaries\Win64\JogoUnreal-Win64-Shipping.exe"), 50);
            Exe(Path.Combine(unreal, @"Engine\Binaries\Win64\CrashReportClient-Win64-Shipping.exe"), 90);
            Exe(Path.Combine(unity, "Jogo.exe"), 20);
            Exe(Path.Combine(unity, "UnityCrashHandler64.exe"), 60);
            Exe(Path.Combine(unity, @"Jogo_Data\StreamingAssets\ffmpeg.exe"), 80);
            Exe(Path.Combine(fundo, "Launcher.exe"), 70);
            Exe(Path.Combine(fundo, @"bin\x64\fundo.exe"), 30);
            Exe(Path.Combine(fundo, @"_CommonRedist\vcredist\2019\algo.exe"), 99);
            Exe(Path.Combine(semExe, "setup.exe"), 5);
            string amostra = Path.Combine(pasta, "amostra");
            Exe(Path.Combine(amostra, "Bola_Trial.exe"), 40);
            Confere(Biblioteca.ProcuraExe(amostra).EndsWith("Bola_Trial.exe"), "só a versão de teste instalada: é ela");
            Exe(Path.Combine(amostra, "Bola.exe"), 30);
            Confere(Biblioteca.ProcuraExe(amostra).EndsWith("Bola.exe"), "jogo completo vem antes da versão de teste");
            Confere(Biblioteca.ProcuraExe(unreal).EndsWith(@"Binaries\Win64\JogoUnreal-Win64-Shipping.exe"), "jogo da Unreal: o -Shipping.exe");
            Confere(Biblioteca.ProcuraExe(unity) == Path.Combine(unity, "Jogo.exe"), "jogo da Unity: o .exe da raiz");
            Confere(Biblioteca.ProcuraExe(fundo) == Path.Combine(fundo, @"bin\x64\fundo.exe"), "sem confundir com o launcher nem com o instalador");
            Confere(Biblioteca.ProcuraExe(semExe) == null, "pasta sem jogo: nada");
            Confere(Biblioteca.ExeDoJogo(new JogoInstalado { Launcher = "Xbox", Pasta = unity }) == null, "jogo do Xbox fica de fora");

            Ajuste a = Catalogo.Busca("placa-por-jogo");
            Texto(Raiz.HKCU, @"Software\Valve\Steam", "SteamPath", steam.Replace('\\', '/'));
            try
            {
                Biblioteca.Lista(true);
                Hardware.Simula(new List<InfoGpu> { new InfoGpu() }, true);
                Confere(a.Le().Motivo == "este PC tem uma placa de vídeo só", "uma placa: não se aplica");
                Hardware.Simula(new List<InfoGpu> { new InfoGpu(), new InfoGpu() }, false);
                Confere(a.Le().Estado == Estado.NaoSeAplica, "duas placas num PC de mesa: não se aplica");
                Hardware.Simula(new List<InfoGpu> { new InfoGpu(), new InfoGpu() }, true);
                string exe = Path.Combine(unity, "Jogo.exe"), outro = Path.Combine(fundo, @"bin\x64\fundo.exe");
                Texto(Raiz.HKCU, PreferenciasGpu, exe, "AppStatus=4096;GpuPreference=1;");
                var antes = Retrato();
                Confere(a.Le().Estado == Estado.Disponivel && a.Aplicar().Ok && a.Le().Estado == Estado.Ativo, "notebook com duas placas: aplicar");
                Confere(Registro.LeTexto(Raiz.HKCU, PreferenciasGpu, exe) == "AppStatus=4096;GpuPreference=2;", "o resto da preferência do jogo fica");
                Confere(Registro.LeTexto(Raiz.HKCU, PreferenciasGpu, outro) == "GpuPreference=2;", "um valor por jogo");
                Confere(a.Ops().Any(o => o.Descricao == "fundo.exe: GpuPreference=2"), "os detalhes mostram o nome do jogo, sem o caminho");
                Confere(a.Desfazer().Ok && Igual(antes, Retrato(), "placa por jogo"), "tudo igual a antes");
                Registro.Apaga(Raiz.HKCU, PreferenciasGpu, exe);
            }
            finally
            {
                Hardware.Simula(null, null);
                Registro.Apaga(Raiz.HKCU, @"Software\Valve\Steam", "SteamPath");
                Biblioteca.Lista(true);
            }
        }

        static List<string> Procura(string texto) { return Catalogo.Todos().Where(a => Catalogo.Combina(a, texto)).Select(a => a.Id).ToList(); }

        [Teste("busca de ajustes sem acento nem maiuscula")]
        static void TesteBusca()
        {
            Confere(Catalogo.Simples("Inicialização RÁPIDA, já é") == "inicializacao rapida, ja e", "tira acento e maiúscula");
            Confere(Procura("ADERENCIA").SequenceEqual(new[] { "teclas-aderencia" }), "acha pelo título sem acento");
            Confere(Procura("superfetch").SequenceEqual(new[] { "sysmain" }) && Procura("aderência").Contains("teclas-aderencia"), "acha com e sem acento");
            Confere(Procura("steam discord").SequenceEqual(new[] { "apps-segundo-plano" }), "procura na nota, com todas as palavras em qualquer ordem");
            Confere(Procura("  tela   piscando ").SequenceEqual(new[] { "mpo" }), "procura na descrição e ignora espaços");
            Confere(Procura("").Count == Catalogo.Todos().Count && Procura("xadrez").Count == 0, "vazia mostra tudo; palavra que não existe, nada");
        }

        [Teste("perfil: exportar e importar")]
        static void TestePerfil()
        {
            string arq = Path.Combine(pasta, "perfil.json");
            Confere(Catalogo.Busca("telemetria").Aplicar().Ok && Catalogo.Busca("nagle").Aplicar().Ok, "perfil: aplicar dois ajustes");
            var ativos = Perfil.Ativos();
            Confere(ativos.Contains("telemetria") && ativos.Contains("nagle") && ativos.Contains("modo-jogo") && !ativos.Contains("mpo"), "perfil: os aplicados e os que já estavam");
            File.WriteAllText(arq, Perfil.Texto(ativos), new UTF8Encoding(false));
            Confere(new FileInfo(arq).Length < 2048 && Perfil.Texto(Catalogo.Todos().Select(a => a.Id)).Length < 2048, "perfil: arquivo pequeno");
            Perfil p = Perfil.Abre(arq);
            Confere(p.Erro == null && p.Ids.SequenceEqual(ativos), "perfil: ida e volta");
            Confere(Catalogo.Busca("nagle").Desfazer().Ok && Catalogo.Busca("telemetria").Desfazer().Ok, "perfil: desfazer");

            Sistema.Build = 19045; Catalogo.Recarrega();
            var antes = Retrato();
            PlanoPerfil plano = Perfil.Le(Perfil.Texto(new[] { "nagle", "mpo", "fse", "rede-economia", "modo-jogo", "janela-otimizada", "efeitos-visuais", "hibernacao", "nagle", "ajuste-de-2030" })).Compara();
            Sistema.Build = 26300; Catalogo.Recarrega();
            Confere(string.Join(",", plano.Mudam.Select(i => i.Ajuste.Id)) == "nagle,fse,rede-economia,mpo", "perfil: o que vai mudar");
            Confere(string.Join(",", plano.Mudam.Where(i => i.Marcado).Select(i => i.Ajuste.Id)) == "nagle", "perfil: os que pedem confirmação ou podem piorar vêm desmarcados");
            Confere(plano.JaAssim.Count == 1 && plano.JaAssim[0].Ajuste.Id == "modo-jogo", "perfil: o que já está assim");
            Confere(plano.NaoServem.Count == 1 && plano.NaoServem[0].Situacao.Motivo == "só existe no Windows 11", "perfil: o que não serve, com o motivo");
            Confere(plano.Desconhecidos == 3, "perfil: id desconhecido e o que não é do catálogo ficam de fora (" + plano.Desconhecidos + ")");
            Confere(Igual(antes, Retrato(), "comparar perfil") && Backup.Todos().Count == 0, "perfil: comparar não muda nada");
        }

        [Teste("perfil: arquivo que nao e de confianca")]
        static void TestePerfilRuim()
        {
            string arq = Path.Combine(pasta, "ruim.json");
            Func<string, string> erro = t => Perfil.Le(t).Erro;
            string bom = Perfil.Texto(new[] { "nagle" });
            Confere(erro(bom) == null, "perfil bom passa");
            Confere(erro(bom.Replace("\"versao\": 1", "\"versao\": 2")).Contains("versão mais nova"), "versão futura: manda atualizar");
            foreach (string v in new[] { "0", "-1", "\"1\"", "1.5", "null", "99999999999" }) Confere(erro(bom.Replace("\"versao\": 1", "\"versao\": " + v)) != null, "versão estranha recusada: " + v);
            foreach (string t in new[] { "", " ", "null", "[]", "42", "{", bom.Substring(0, bom.Length / 2), "\0\0\0", "MZ\u0090", "{\"app\":\"Outro\",\"tipo\":\"perfil\",\"versao\":1,\"ajustes\":[]}",
                                         "{\"app\":\"Sato_fps\",\"tipo\":\"atualizacao\",\"versao\":1,\"ajustes\":[]}", "{\"app\":\"Sato_fps\",\"tipo\":\"perfil\",\"versao\":1}",
                                         "{\"app\":\"Sato_fps\",\"tipo\":\"perfil\",\"versao\":1,\"ajustes\":\"nagle\"}", new string('[', 5000) })
                Confere(erro(t) != null, "arquivo estragado recusado: " + t.Substring(0, Math.Min(30, t.Length)).Trim('\0'));
            Confere(erro(Perfil.Texto(Enumerable.Range(0, 5000).Select(i => "a" + i))) != null, "itens demais: recusado");

            Confere(erro("{\"app\":\"Sato_fps\",\"tipo\":\"perfil\",\"versao\":1,\"x\":{\"__type\":\"System.Diagnostics.Process\"},\"ajustes\":[\"nagle\"]}") != null, "arquivo que pede para criar um tipo do .NET: recusado");

            // so ids: caminho, chave, valor, numero e lista dentro da lista nao passam
            Perfil p = Perfil.Le("{\"app\":\"Sato_fps\",\"tipo\":\"perfil\",\"versao\":1,\"extra\":{\"comando\":\"calc.exe\"},\"ajustes\":[\"nagle\",\"HKLM\\\\SOFTWARE\\\\X\",\"..\\\\..\\\\x.exe\",\"NAGLE\",\"nagle\\n\",7,null,[\"mpo\"],{\"id\":\"mpo\",\"valor\":1},\"" + new string('a', 500) + "\"]}");
            Confere(p.Erro == null && p.Ids.SequenceEqual(new[] { "nagle" }) && p.Ignorados == 9, "só o que parece um id passa (" + p.Ids.Count + ", " + p.Ignorados + ")");

            File.WriteAllText(arq, bom + new string(' ', Perfil.Maximo));
            Confere(Perfil.Abre(arq).Erro.Contains("grande demais"), "arquivo gigante recusado");
            File.WriteAllBytes(arq, new byte[] { 0xFF, 0xFE, 0x00, 0xD8, 0x80, 0x81 });
            Confere(Perfil.Abre(arq).Erro != null, "arquivo que não é texto recusado");
            Confere(Perfil.Abre(Path.Combine(pasta, "nao-existe.json")).Erro.Contains("não deu para abrir"), "arquivo que não existe");
            File.WriteAllText(arq, bom, new UTF8Encoding(true));
            Confere(Perfil.Abre(arq).Erro == null, "salvo de novo pelo Bloco de Notas (com BOM) abre");
        }
    }
}
