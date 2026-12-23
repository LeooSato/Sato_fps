using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Sato_fps
{
    // Roda sem administrador. Todo o registro vai para HKCU\Software\Sato_fps-Teste-<numero> e
    // servicos, energia, bcdedit e efeitos viram de mentira: nada do PC de verdade muda.
    public static partial class Testes
    {
        static readonly string RaizTeste = @"Software\Sato_fps-Teste-" + Process.GetCurrentProcess().Id;
        static int ok, falhas;
        static string pasta;

        static void Confere(bool condicao, string nome)
        {
            if (condicao) ok++;
            else { falhas++; Console.WriteLine("  FALHOU: " + nome); }
        }

        // Todo metodo com [Teste("nome")] entra sozinho na lista, em qualquer arquivo da pasta testes
        [AttributeUsage(AttributeTargets.Method)]
        class TesteAttribute : Attribute { public readonly string Nome; public TesteAttribute(string nome) { Nome = nome; } }

        static readonly KeyValuePair<string, Action>[] Lista =
            typeof(Testes).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .Where(m => m.IsDefined(typeof(TesteAttribute), false)).OrderBy(m => m.MetadataToken)
                .Select(m => new KeyValuePair<string, Action>(((TesteAttribute)m.GetCustomAttributes(typeof(TesteAttribute), false)[0]).Nome, (Action)Delegate.CreateDelegate(typeof(Action), m)))
                .ToArray();

        // Sem argumentos: divide os testes em processos que rodam ao mesmo tempo (cada um com a sua
        // pasta e a sua chave de registro) e junta o resultado. --parte 0/4 roda so uma das partes.
        public static int Main(string[] args)
        {
            int papel = FazPapelDeVersaoNova(args);
            if (papel >= 0) return papel;
            Console.OutputEncoding = Encoding.UTF8;
            if (args.Length < 2 || args[0] != "--parte") return RodaTudo();
            int i = int.Parse(args[1].Split('/')[0]), n = int.Parse(args[1].Split('/')[1]);
            string raiz = pasta = Path.Combine(Path.GetTempPath(), "Sato_fps-testes-" + Process.GetCurrentProcess().Id);
            try
            {
                // cada teste comeca do zero: a divisao em partes muda com o processador e a ordem nao pode mudar o resultado
                for (int k = i; k < Lista.Length; k += n) { pasta = Path.Combine(raiz, k.ToString()); Prepara(); Roda(Lista[k].Key, Lista[k].Value); }
            }
            finally
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(RaizTeste, false); } catch { }
                try { Directory.Delete(raiz, true); } catch { }
            }
            Console.WriteLine("#" + ok + ";" + falhas);
            return falhas == 0 ? 0 : 1;
        }

        static int RodaTudo()
        {
            var relogio = Stopwatch.StartNew();
            int n = Math.Max(2, Math.Min(6, Environment.ProcessorCount / 2));
            var saidas = new string[n];
            System.Threading.Tasks.Parallel.For(0, n, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = n }, i =>
            {
                var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--parte " + i + "/" + n);
                psi.UseShellExecute = false; psi.RedirectStandardOutput = true; psi.StandardOutputEncoding = Encoding.UTF8; psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi)) { saidas[i] = p.StandardOutput.ReadToEnd(); p.WaitForExit(); }
            });
            foreach (string s in saidas)
            {
                Match m = Regex.Match(s, @"#(\d+);(\d+)");
                Console.Write(Regex.Replace(s, @"#\d+;\d+\s*", ""));
                if (!m.Success) { falhas++; Console.WriteLine("  ERRO: uma parte dos testes parou no meio"); continue; }
                ok += int.Parse(m.Groups[1].Value); falhas += int.Parse(m.Groups[2].Value);
            }
            Console.WriteLine();
            Console.WriteLine((falhas == 0 ? "TUDO CERTO: " + ok + " verificações" : falhas + " FALHAS de " + (ok + falhas)) + " em " + relogio.Elapsed.TotalSeconds.ToString("0.0") + " s");
            return falhas == 0 ? 0 : 1;
        }

        static void Roda(string nome, Action teste)
        {
            var t = Stopwatch.StartNew();
            try { teste(); }
            catch (Exception e) { falhas++; Console.WriteLine("  ERRO: " + e); }
            Console.WriteLine("- " + nome + " (" + t.ElapsedMilliseconds + " ms)");
        }

        static void Prepara()
        {
            Sistema.Simulado = true;
            Sistema.Build = 26300;
            Registro.RaizTeste = RaizTeste;
            try { Registry.CurrentUser.DeleteSubKeyTree(RaizTeste, false); } catch { }
            Registry.CurrentUser.CreateSubKey(RaizTeste).Dispose();
            Directory.CreateDirectory(pasta);
            Dados.Prepara(Path.Combine(pasta, "dados"), false);
            Backup.Carrega();
            Servicos.LimpaSimulacao();
            Servicos.Simula("DiagTrack", "Automatic", true, "Experiências do Usuário Conectado e Telemetria", @"C:\Windows\System32\svchost.exe");
            Servicos.Simula("WSearch", "AutomaticDelayed", true, "Windows Search", @"C:\Windows\system32\SearchIndexer.exe");
            Servicos.Simula("SysMain", "Automatic", false, "SysMain", @"C:\Windows\system32\svchost.exe");
            var planos = new Dictionary<Guid, string>();
            planos[Energia.Equilibrado] = "Equilibrado";
            planos[Energia.AltoDesempenho] = "Alto desempenho";
            Energia.Simula(Energia.AltoDesempenho, planos);
            Bcd.LimpaSimulacao();
            Spi.LimpaSimulacao();
            // o que os ajustes procuram para saber se servem para o PC
            Registro.Cria(Raiz.HKCU, @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages\Microsoft.Copilot_1.0.0.0_x64__8wekyb3d8bbwe").Dispose();
            Registro.Grava(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{11111111-2222-3333-4444-555555555555}", "DhcpIPAddress", "192.168.0.10", RegistryValueKind.String);
            Registro.Grava(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{66666666-2222-3333-4444-555555555555}", "DhcpIPAddress", "0.0.0.0", RegistryValueKind.String);
            PreparaAjustesNovos();
            Catalogo.Recarrega();
        }

        // Retrato de tudo que os ajustes podem mudar
        static List<string> Retrato()
        {
            var l = new List<string>();
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RaizTeste)) Percorre(k, "", l);
            foreach (InfoServico s in Servicos.Lista().OrderBy(s => s.Nome)) l.Add("servico " + s.Nome + " " + s.Inicio + " " + s.Rodando);
            l.Add("energia " + Energia.Ativo() + " planos=" + string.Join(",", Energia.Planos().Select(g => g.ToString()).OrderBy(x => x)));
            l.Add("bcd " + (Bcd.Le("disabledynamictick") ?? "(nada)"));
            l.Add("mouse " + string.Join(",", Spi.LeMouse()));
            foreach (var kv in Efeitos.Atual()) l.Add("efeito " + kv.Key + "=" + kv.Value);
            l.Add("efeito geral=" + Efeitos.Busca("efeitos-ui").Le());
            return l;
        }

        static void Percorre(RegistryKey k, string caminho, List<string> l)
        {
            l.Add("chave " + caminho);
            foreach (string n in k.GetValueNames().OrderBy(x => x))
                l.Add("valor " + caminho + "|" + n + "|" + k.GetValueKind(n) + "|" + Registro.ParaTexto(k.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames), k.GetValueKind(n)));
            foreach (string s in k.GetSubKeyNames().OrderBy(x => x))
                using (RegistryKey sub = k.OpenSubKey(s)) Percorre(sub, caminho + "\\" + s, l);
        }

        static bool Igual(List<string> a, List<string> b, string nome)
        {
            var falta = a.Except(b).ToList();
            var sobra = b.Except(a).ToList();
            if (falta.Count == 0 && sobra.Count == 0) return true;
            Console.WriteLine("  diferença em " + nome + ":");
            foreach (string s in falta.Take(8)) Console.WriteLine("    antes, sumiu: " + s);
            foreach (string s in sobra.Take(8)) Console.WriteLine("    depois, sobrou: " + s);
            return false;
        }

        [Teste("registro: texto e numeros")]
        static void TesteRegistro()
        {
            Registro.Grava(Raiz.HKLM, @"X\Y", "d", unchecked((int)0xFFFFFFFF), RegistryValueKind.DWord);
            Confere(Registro.Igual(Registro.Le(Raiz.HKLM, @"X\Y", "d"), 4294967295L), "DWORD 0xFFFFFFFF");
            Confere(Registro.ParaTexto(Registro.Le(Raiz.HKLM, @"X\Y", "d"), RegistryValueKind.DWord) == "4294967295", "DWORD em texto");
            var bin = new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 };
            Confere(Registro.Igual(Registro.DeTexto(Registro.ParaTexto(bin, RegistryValueKind.Binary), RegistryValueKind.Binary), bin), "binário ida e volta");
            var multi = new[] { "a", "b c", "" };
            Confere(Registro.Igual(Registro.DeTexto(Registro.ParaTexto(multi, RegistryValueKind.MultiString), RegistryValueKind.MultiString), multi), "multi-string ida e volta");
            Confere(Registro.ChavesQueFaltam(Raiz.HKLM, @"X\Y\Z\W").SequenceEqual(new[] { @"X\Y\Z", @"X\Y\Z\W" }), "chaves que faltam");
            Registry.CurrentUser.DeleteSubKeyTree(RaizTeste + @"\HKLM\X");
        }

        [Teste("cada ajuste do catalogo: aplicar, aplicar de novo, desfazer")]
        static void TesteCatalogo()
        {
            foreach (Ajuste a in Catalogo.Todos())
            {
                var antes = Retrato();
                var s = a.Le();
                if (s.Estado == Estado.NaoSeAplica) { Console.WriteLine("    (" + a.Id + " não se aplica: " + s.Motivo + ")"); continue; }
                var r = a.Aplicar();
                Confere(r.Ok, a.Id + ": aplicar (" + r.Mensagem + ")");
                Confere(a.Le().Estado == Estado.Ativo, a.Id + ": fica Ativo");
                var originais = Backup.Do(a.Id).Select(o => o.Chave() + "=" + o.Existia + ":" + o.Valor).OrderBy(x => x).ToList();
                Confere(originais.Count > 0, a.Id + ": guardou o original");
                r = a.Aplicar();
                Confere(r.Ok, a.Id + ": aplicar de novo");
                var depois = Backup.Do(a.Id).Select(o => o.Chave() + "=" + o.Existia + ":" + o.Valor).OrderBy(x => x).ToList();
                Confere(originais.SequenceEqual(depois), a.Id + ": aplicar de novo não troca o original");
                Backup.Carrega();      // como se o app tivesse fechado e aberto de novo
                Confere(Backup.Do(a.Id).Count == originais.Count, a.Id + ": backup sobrevive ao fechar o app");
                r = a.Desfazer();
                Confere(r.Ok, a.Id + ": desfazer (" + r.Mensagem + ")");
                Confere(!Backup.Tem(a.Id), a.Id + ": backup limpo depois de desfazer");
                Confere(Igual(antes, Retrato(), a.Id), a.Id + ": tudo igual a antes");
            }
            Confere(Catalogo.Todos().Count == 31, "31 ajustes no catálogo (" + Catalogo.Todos().Count + ")");
        }

        static readonly Random sorte = new Random(7);

        // Coloca valores aleatorios onde os ajustes mexem e confere que voltam exatamente
        [Teste("valores que ja existiam voltam iguais")]
        static void TesteValoresExistentes()
        {
            foreach (Ajuste a in Catalogo.Todos())
            {
                if (a.Le().Estado == Estado.NaoSeAplica) continue;
                foreach (Op op in a.Ops())
                {
                    var reg = op as OpRegistro;
                    if (reg == null || op is OpDirectX) continue;
                    if (reg.TipoValor == RegistryValueKind.String) Registro.Grava(reg.Raiz, reg.Caminho, reg.Nome, "valor-" + sorte.Next(1000), RegistryValueKind.String);
                    else Registro.Grava(reg.Raiz, reg.Caminho, reg.Nome, sorte.Next(100, 100000), RegistryValueKind.DWord);
                }
                if (a.DepoisDeMudar != null) a.DepoisDeMudar();
                var antes = Retrato();
                Confere(a.Aplicar().Ok, a.Id + ": aplicar sobre valores existentes");
                Confere(a.Desfazer().Ok, a.Id + ": desfazer sobre valores existentes");
                Confere(Igual(antes, Retrato(), a.Id + " (existentes)"), a.Id + ": valores existentes voltaram");
            }
        }

        [Teste("Windows 10: apps em segundo plano")]
        static void TesteWindows10()
        {
            Sistema.Build = 19045;
            Catalogo.Recarrega();
            Ajuste a = Catalogo.Busca("apps-segundo-plano");
            Confere(a.Ops().Count == 2, "Windows 10 usa também o GlobalUserDisabled");
            Confere(Catalogo.Busca("janela-otimizada").Le().Estado == Estado.NaoSeAplica, "janela otimizada não aparece no Windows 10");
            var antes = Retrato();
            Confere(a.Aplicar().Ok && a.Desfazer().Ok, "aplicar e desfazer no Windows 10");
            Confere(Igual(antes, Retrato(), "win10"), "Windows 10 volta igual");
            Sistema.Build = 26300;
            Catalogo.Recarrega();
        }

        [Teste("DirectXUserGlobalSettings junta sem apagar")]
        static void TesteDirectX()
        {
            const string k = @"Software\Microsoft\DirectX\UserGpuPreferences";
            Registro.Grava(Raiz.HKCU, k, "DirectXUserGlobalSettings", "VRROptimizeEnable=0;", RegistryValueKind.String);
            Ajuste a = Catalogo.Busca("janela-otimizada");
            Confere(a.Le().Estado == Estado.Disponivel, "DirectX: disponível");
            Confere(a.Aplicar().Ok, "DirectX: aplicar");
            Confere(Registro.LeTexto(Raiz.HKCU, k, "DirectXUserGlobalSettings") == "VRROptimizeEnable=0;SwapEffectUpgradeEnable=1;", "DirectX: manteve o que já existia");
            Confere(a.Desfazer().Ok, "DirectX: desfazer");
            Confere(Registro.LeTexto(Raiz.HKCU, k, "DirectXUserGlobalSettings") == "VRROptimizeEnable=0;", "DirectX: voltou ao original");
            Confere(OpDirectX.Junta("SwapEffectUpgradeEnable=0;AutoHDREnable=1;", "SwapEffectUpgradeEnable", "1") == "SwapEffectUpgradeEnable=1;AutoHDREnable=1;", "DirectX: troca só o item");
            Registro.Apaga(Raiz.HKCU, k, "DirectXUserGlobalSettings");
        }

        [Teste("inicializacao (StartupApproved)")]
        static void TesteInicializacao()
        {
            const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
            const string aprov = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
            Registro.Grava(Raiz.HKCU, run, "AppTeste", "\"C:\\Programas\\Teste\\teste.exe\" --minimizado", RegistryValueKind.String);
            Registro.Grava(Raiz.HKCU, run, "OutroApp", "C:\\x\\outro.exe", RegistryValueKind.String);
            Registro.Grava(Raiz.HKCU, run, "vgtray", "\"C:\\Program Files\\Riot Vanguard\\vgtray.exe\"", RegistryValueKind.String);
            var original = new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
            Registro.Grava(Raiz.HKCU, aprov, "AppTeste", original, RegistryValueKind.Binary);
            var antes = Retrato();

            var lista = Inicializacao.Lista();
            ItemInicio item = lista.First(i => i.Nome == "AppTeste");
            Confere(item.Ligado && item.Exe == @"C:\Programas\Teste\teste.exe", "inicialização: lê o item e o exe");
            Confere(Inicializacao.Alterna(item).Ok, "inicialização: desligar");
            byte[] b = (byte[])Registro.Le(Raiz.HKCU, aprov, "AppTeste");
            Confere(b[0] == 3 && BitConverter.ToInt64(b, 4) > 0, "inicialização: grava 03 + data, como o Gerenciador de Tarefas");
            item = Inicializacao.Lista().First(i => i.Nome == "AppTeste");
            Confere(!item.Ligado, "inicialização: aparece desligado");
            Confere(Inicializacao.Alterna(item).Ok, "inicialização: ligar de novo");
            Confere(Registro.Igual(Registro.Le(Raiz.HKCU, aprov, "AppTeste"), original), "inicialização: bytes originais de volta");

            ItemInicio outro = Inicializacao.Lista().First(i => i.Nome == "OutroApp");
            Confere(outro.Ligado, "inicialização: sem valor = ligado");
            Confere(Inicializacao.Alterna(outro).Ok && Inicializacao.Alterna(Inicializacao.Lista().First(i => i.Nome == "OutroApp")).Ok, "inicialização: desliga e liga sem valor");
            Confere(Registro.Le(Raiz.HKCU, aprov, "OutroApp") == null, "inicialização: valor que não existia some de novo");

            ItemInicio ac = Inicializacao.Lista().First(i => i.Nome == "vgtray");
            Confere(ac.Travado, "inicialização: Vanguard fica travado");
            Confere(!Inicializacao.Alterna(ac).Ok, "inicialização: o app não desliga o anti-cheat");
            Confere(Igual(antes, Retrato(), "inicialização"), "inicialização: tudo igual a antes");
            Registro.Apaga(Raiz.HKCU, run, "AppTeste"); Registro.Apaga(Raiz.HKCU, run, "OutroApp"); Registro.Apaga(Raiz.HKCU, run, "vgtray");
            Registro.Apaga(Raiz.HKCU, aprov, "AppTeste");
        }

        [Teste("efeitos visuais e perfis")]
        static void TesteEfeitos()
        {
            var inicial = Efeitos.Atual();
            Confere(Efeitos.Lista.Count == 18, "18 efeitos (" + Efeitos.Lista.Count + ")");
            Confere(Efeitos.PerfilDe(inicial) == "personalizado", "efeitos: começa personalizado");
            var antes = Retrato();
            Confere(Efeitos.Ajuste(Efeitos.Perfil("desempenho")).Aplicar().Ok, "efeitos: aplicar Desempenho");
            Confere(Efeitos.PerfilDe(Efeitos.Atual()) == "desempenho", "efeitos: Windows fica em Desempenho");
            int guardados = Backup.Do(Efeitos.IdAjuste).Count;
            Confere(Efeitos.Ajuste(Efeitos.Perfil("equilibrado")).Aplicar().Ok, "efeitos: aplicar Equilibrado");
            Confere(Efeitos.PerfilDe(Efeitos.Atual()) == "equilibrado", "efeitos: Windows fica em Equilibrado");
            Confere(Backup.Do(Efeitos.IdAjuste).Count == guardados, "efeitos: trocar de perfil não troca o original");
            Confere(Efeitos.Perfil("desempenho").Count(kv => kv.Value) == 2 && Efeitos.Perfil("equilibrado").Count(kv => kv.Value) == 6, "efeitos: 2 e 6 itens ligados");
            Backup.Carrega();
            Confere(Efeitos.AjusteAtual().Desfazer().Ok, "efeitos: desfazer");
            Confere(Igual(antes, Retrato(), "efeitos"), "efeitos: tudo igual a antes");
        }

        [Teste("desfazer tudo")]
        static void TesteDesfazerTudo()
        {
            var antes = Retrato();
            string[] ids = { "plano-maximo", "telemetria", "dicas-anuncios", "pesquisa", "dynamic-tick", "mouse-aceleracao", "cs2-prioridade", "nagle" };
            foreach (string id in ids) Confere(Catalogo.Busca(id).Aplicar().Ok, "desfazer tudo: aplicar " + id);
            Confere(Efeitos.Ajuste(Efeitos.Perfil("desempenho")).Aplicar().Ok, "desfazer tudo: aplicar efeitos");
            Confere(Energia.Planos().Count == 3, "desfazer tudo: criou o plano Desempenho Máximo");
            Backup.Carrega();
            var r = Ajuste.DesfazerTudo(Catalogo.Busca);
            Confere(r.Ok, "desfazer tudo (" + r.Mensagem + ")");
            Confere(Backup.Todos().Count == 0, "desfazer tudo: backup vazio");
            Confere(Energia.Planos().Count == 2, "desfazer tudo: apagou o plano criado");
            Confere(Igual(antes, Retrato(), "desfazer tudo"), "desfazer tudo: tudo igual a antes");
            Confere(Backup.Pendentes().Any(p => p.Id == "nagle"), "desfazer tudo: avisa que precisa reiniciar");
        }

        [Teste("cs2_video.txt numa copia")]
        static void TesteCs2Video()
        {
            if (Cs2Config.Rodando()) { Console.WriteLine("    (CS2 aberto: teste do arquivo pulado)"); return; }
            string arq = Path.Combine(pasta, "cs2_video.txt");
            string texto = "\"video.cfg\"\n{\n\t\"setting.defaultres\"\t\t\"1152\"\n\t\"setting.refreshrate_numerator\"\t\t\"240\"\n\t\"setting.r_low_latency\"\t\t\"0\"\n}\n";
            File.WriteAllText(arq, texto, new UTF8Encoding(false));
            var a = new Ajuste();
            a.Id = "cs2-teste"; a.Titulo = "teste";
            a.CriaOps = () => new List<Op> { new OpCs2(arq, "setting.refreshrate_numerator", "320"), new OpCs2(arq, "setting.refreshrate_denominator", "1"), new OpCs2(arq, "setting.r_low_latency", "1") };
            Confere(a.Aplicar().Ok, "cs2: aplicar");
            var v = Cs2Config.Le(arq);
            Confere(v["setting.refreshrate_numerator"] == "320" && v["setting.refreshrate_denominator"] == "1" && v["setting.r_low_latency"] == "1", "cs2: valores novos");
            Confere(v["setting.defaultres"] == "1152", "cs2: o resto ficou igual");
            Confere(File.Exists(Path.Combine(pasta, "cs2_video.antes-do-sato_fps.txt")), "cs2: fez cópia antes");
            Confere(a.Desfazer().Ok, "cs2: desfazer");
            Confere(File.ReadAllText(arq) == texto, "cs2: arquivo idêntico ao original");
            Confere(Cs2Config.ModoTela(new Dictionary<string, string> { { "setting.fullscreen", "1" }, { "setting.coop_fullscreen", "0" } }) == "Tela cheia", "cs2: tela cheia");
            Confere(Cs2Config.ModoTela(new Dictionary<string, string> { { "setting.fullscreen", "1" }, { "setting.coop_fullscreen", "1" } }) == "Tela cheia em janela", "cs2: tela cheia em janela");
        }

        [Teste("leitura do log de FPS")]
        static void TesteLogFps()
        {
            string log = Path.Combine(pasta, "medicao-fps.log");
            File.WriteAllText(log,
                "Loading map\n[VProf] Summary of 900 frames, blah\n[VProf] FPS: Avg=300.0, P1=150.0\n" +      // 3 s: ignora
                "[VProf] Summary of 54846 frames\n[VProf] FPS: Avg=187.5, P1=104.7\n" +
                "[VProf] Summary of 120000 frames\n[VProf] FPS: Avg=400.0, P1=210.9\n");
            var m = Medicao.LeLog(log);
            Confere(m.Count == 2, "FPS: dois relatórios válidos (" + m.Count + ")");
            Confere(m.Count == 2 && m[0].Media == 187 && m[0].Low == 104 && m[0].Segundos == 292, "FPS: números do primeiro");
            Confere(m.Count == 2 && m[1].Segundos == 300 && m[1].Low == 210, "FPS: números do segundo");
            Medicao.Grava("teste; com ponto e vírgula", "Energia 20", m, 97);
            var h = Medicao.Historico(10);
            Confere(h.Count == 2 && h[0].FpsMedio == "400" && h[0].UsoGpu == "97" && h[0].Nota == "teste, com ponto e vírgula", "FPS: grava e lê o CSV");
            Confere(Medicao.LeLog(Path.Combine(pasta, "nao-existe.log")).Count == 0, "FPS: sem arquivo, sem medida");
        }

        [Teste("overclock: recusa fora do limite e desfaz")]
        static void TesteOc()
        {
            var limites = new Dictionary<int, int[]>();
            limites[GpuAmd.Energia] = new[] { 0, 20, 0 };
            limites[GpuAmd.Memoria] = new[] { 1750, 1900, 1750 };
            limites[GpuAmd.Clock] = new[] { 500, 2900, 2629 };
            GpuAmd.Simula(limites);
            var plano = GpuAmd.Plano(30, 1850, 0);
            Confere(plano.Count == 2 && !plano[0].Cabe && plano[1].Cabe, "OC: 30% de energia não cabe");
            var ligados = new List<ItemOc>();
            Confere(GpuAmd.Aplica(plano, ligados) != null && ligados.Count == 0, "OC: recusa o plano inteiro");
            Confere(GpuAmd.Le(GpuAmd.Energia)[2] == 0 && GpuAmd.Le(GpuAmd.Memoria)[2] == 1750, "OC: nada mudou");
            plano = GpuAmd.Plano(-1, 1850, 0);
            Confere(plano.Count == 2 && plano[0].Novo == 20 && plano.All(i => i.Cabe), "OC: -1 usa o máximo do driver");
            Confere(GpuAmd.Aplica(plano, ligados) == null && GpuAmd.Le(GpuAmd.Memoria)[2] == 1850, "OC: aplica");
            Confere(GpuAmd.Desfaz(ligados).Count == 0 && GpuAmd.Le(GpuAmd.Energia)[2] == 0 && GpuAmd.Le(GpuAmd.Memoria)[2] == 1750, "OC: desfaz");
            Confere(GpuAmd.Plano(0, 0, 0).Count == 0, "OC: tudo 0 = nada a mudar");
            GpuAmd.Simula(null);
        }

        [Teste("modo jogo: curingas e caminhos")]
        static void TesteModoJogo()
        {
            Confere(ModoJogo.Bate("postgresql-x64-16", new[] { "postgresql*" }), "curinga no fim");
            Confere(ModoJogo.Bate("Servico GamersClub Anticheat", new[] { "*GamersClub*" }), "curinga dos dois lados");
            Confere(!ModoJogo.Bate("MySQLRouter", new[] { "MySQL" }), "sem curinga precisa ser igual");
            Confere(ModoJogo.Bate("steam", new[] { "Steam" }), "sem diferença de maiúsculas");
            Confere(Servicos.CaminhoExe("\"C:\\Program Files\\X\\x.exe\" -k netsvcs") == @"C:\Program Files\X\x.exe", "caminho entre aspas");
            Confere(Servicos.CaminhoExe(@"C:\Windows\system32\svchost.exe -k LocalSystemNetworkRestricted -p") == @"C:\Windows\system32\svchost.exe", "caminho sem aspas");
            Confere(Servicos.CaminhoExe(@"\SystemRoot\System32\drivers\x.sys").EndsWith(@"\System32\drivers\x.sys") && !Servicos.CaminhoExe(@"\SystemRoot\System32\drivers\x.sys").StartsWith(@"\"), "caminho de driver");
            var cfg = new Config();
            var alvos = ModoJogo.ServicosAlvo(false).Select(s => s.Nome).ToList();
            Confere(alvos.Contains("DiagTrack") && alvos.Contains("WSearch") && !alvos.Contains("SysMain"), "modo jogo: para só o que está rodando e está na lista");
        }

        [Teste("limpeza so apaga o que e velho e nao segue atalho de pasta")]
        static void TesteLimpeza()
        {
            string raiz = Path.Combine(pasta, "limpeza"), fora = Path.Combine(pasta, "fora");
            Directory.CreateDirectory(Path.Combine(raiz, "sub"));
            Directory.CreateDirectory(fora);
            string velho = Path.Combine(raiz, "velho.tmp"), novo = Path.Combine(raiz, "novo.tmp"), velhoSub = Path.Combine(raiz, @"sub\velho2.tmp");
            string extraido = Path.Combine(raiz, "extraido.dll"), protegido = Path.Combine(fora, "importante.txt");
            foreach (string f in new[] { velho, novo, velhoSub, extraido, protegido }) File.WriteAllText(f, "conteúdo");
            DateTime antigo = DateTime.Now.AddDays(-3);
            foreach (string f in new[] { velho, velhoSub, protegido }) { File.SetCreationTime(f, antigo); File.SetLastWriteTime(f, antigo); }
            File.SetLastWriteTime(extraido, antigo);      // como um instalador recem-extraido: criado agora, data antiga
            int c;
            Sistema.Executa(Environment.GetEnvironmentVariable("ComSpec"), "/c mklink /J \"" + Path.Combine(raiz, "atalho") + "\" \"" + fora + "\"", out c, 10000);
            Confere(c == 0, "limpeza: criou atalho de pasta para o teste");
            long bytes; int arquivos;
            Limpeza.LimpaPasta(raiz, DateTime.Now.AddHours(-24), out bytes, out arquivos);
            Confere(!File.Exists(velho) && !File.Exists(velhoSub), "limpeza: apagou os velhos");
            Confere(File.Exists(novo) && File.Exists(extraido), "limpeza: manteve os novos e o recém-extraído");
            Confere(File.Exists(protegido), "limpeza: não entrou no atalho de pasta");
            Confere(arquivos == 2, "limpeza: contou 2 arquivos (" + arquivos + ")");
            Confere(Limpeza.Tamanho(1536) == "2 KB" && Limpeza.Tamanho(5L << 30) == "5,0 GB" || Limpeza.Tamanho(5L << 30) == "5.0 GB", "limpeza: tamanho legível");
        }
        [Teste("Valorant: .ini numa copia (BOM, CRLF, secoes)")]
        static void TesteValorantIni()
        {
            if (Valorant.Rodando()) { Console.WriteLine("    (Valorant aberto: teste pulado)"); return; }
            string sec = Valorant.SecaoMaquina;
            string arq = Path.Combine(pasta, "GameUserSettings.ini");
            string texto = "[" + sec + "]\r\nbUseVSync=True\r\nResolutionSizeX=1920\r\n\r\n[ScalabilityGroups]\r\nsg.ResolutionQuality=100\r\n";
            byte[] original = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(new UTF8Encoding(false).GetBytes(texto)).ToArray();
            File.WriteAllBytes(arq, original);
            Confere(Ini.Le(arq, sec, "bUseVSync") == "True", "ini: lê o valor na seção");
            Confere(Ini.Le(arq, "ScalabilityGroups", "bUseVSync") == null, "ini: não mistura seções");
            Confere(Ini.Le(arq)["ResolutionSizeX"] == "1920", "ini: lê o arquivo todo");

            var a = new Ajuste();
            a.Id = "valorant-teste"; a.Titulo = "teste";
            a.CriaOps = () => new List<Op> {
                new OpIni(arq, sec, "bUseVSync", "False", Valorant.Processo),
                new OpIni(arq, sec, "PreferredFullscreenMode", "0", Valorant.Processo) };
            Confere(a.Le().Estado == Estado.Disponivel, "ini: disponível");
            Confere(a.Aplicar().Ok, "ini: aplicar");
            Confere(a.Le().Estado == Estado.Ativo, "ini: fica Ativo");
            Confere(Ini.Le(arq, sec, "bUseVSync") == "False" && Ini.Le(arq, sec, "PreferredFullscreenMode") == "0", "ini: valores novos");
            Confere(Ini.Le(arq, "ScalabilityGroups", "sg.ResolutionQuality") == "100", "ini: o resto ficou igual");
            byte[] depois = File.ReadAllBytes(arq);
            string textoDepois = new UTF8Encoding(false).GetString(depois, 3, depois.Length - 3);
            Confere(depois[0] == 0xEF && depois[1] == 0xBB && depois[2] == 0xBF, "ini: manteve o BOM");
            Confere(textoDepois.Replace("\r\n", "").IndexOf('\n') < 0, "ini: manteve as quebras CRLF");
            Confere(textoDepois.Contains("ResolutionSizeX=1920\r\nPreferredFullscreenMode=0\r\n\r\n[ScalabilityGroups]"), "ini: chave nova entra no fim da seção certa");
            Confere(File.Exists(Path.Combine(pasta, "GameUserSettings.antes-do-sato_fps.ini")), "ini: fez cópia antes");
            Confere(a.Desfazer().Ok, "ini: desfazer");
            Confere(File.ReadAllBytes(arq).SequenceEqual(original), "ini: arquivo idêntico ao original");

            Ini.Define(arq, "Nova", "x", "1");
            Confere(Ini.Le(arq, "Nova", "x") == "1" && Ini.Le(arq, sec, "bUseVSync") == "True", "ini: cria seção nova no fim");
            Ini.Remove(arq, "Nova", "x");
            Confere(Ini.Le(arq, "Nova", "x") == null, "ini: remove a chave");

            File.WriteAllBytes(arq, original);
            var v = new ValorantInfo();
            v.ArquivoMaquina = arq;
            var ajustes = Valorant.Ajustes(v);
            Confere(ajustes.Count == 2 && ajustes.All(x => x.Le().Estado == Estado.Disponivel), "valorant: os dois ajustes disponíveis");
            Confere(Valorant.Ajustes(new ValorantInfo()).All(x => x.Le().Estado == Estado.NaoSeAplica), "valorant: sem arquivo não se aplica");
            Confere(Valorant.ModoTela("0") == "Tela cheia" && Valorant.ModoTela("1") == "Janela sem borda" && Valorant.ModoTela(null) == "padrão", "valorant: modo de tela");
            Confere(Valorant.Qualidade("3") == "Altíssima" && Valorant.Qualidade(null) == "padrão", "valorant: qualidade");
            var conta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            conta["EAresBoolSettingName::ImproveClarity"] = "True";
            Confere(Valorant.Sim(conta, "EAresBoolSettingName::ImproveClarity") == true && Valorant.Conta(conta, "Bool", "ImproveClarity") == "True", "valorant: lê a conta");
        }

        [Teste("Discord: settings.json numa copia")]
        static void TesteDiscord()
        {
            string appAntes = Discord.PastaApp, dadosAntes = Discord.PastaDados;
            try
            {
                string app = Path.Combine(pasta, "DiscordApp"), dados = Path.Combine(pasta, "discord");
                Directory.CreateDirectory(Path.Combine(app, "app-1.0.9274"));
                Directory.CreateDirectory(Path.Combine(app, "app-1.0.10012"));
                File.WriteAllText(Path.Combine(app, "Update.exe"), "");
                Directory.CreateDirectory(dados);
                string cfg = Path.Combine(dados, "settings.json");
                File.WriteAllText(cfg, "{\n  \"BACKGROUND_COLOR\": \"#202225\",\n  \"IS_MAXIMIZED\": false,\n  \"WINDOW_BOUNDS\": {\n    \"x\": 10,\n    \"width\": 1280\n  }\n}", new UTF8Encoding(false));
                Discord.PastaApp = app; Discord.PastaDados = dados; Discord.NaoMexerNoProcesso = true;
                var js = new JavaScriptSerializer();
                string antes = js.Serialize(Discord.LeJson(cfg));

                DiscordInfo info = Discord.Acha();
                Confere(info.Instalado && info.Versao == "1.0.10012" && info.Configuracoes == cfg, "discord: acha a versão mais nova (" + info.Versao + ")");
                Ajuste a = Discord.AjusteAceleracao();
                Confere(a.Le().Estado == Estado.Disponivel, "discord: sem a chave = aceleração ligada");
                Confere(a.Aplicar().Ok, "discord: aplicar");
                var d = Discord.LeJson(cfg);
                Confere(Equals(d["enableHardwareAcceleration"], false), "discord: gravou false");
                var janela = d["WINDOW_BOUNDS"] as Dictionary<string, object>;
                Confere(d["BACKGROUND_COLOR"] as string == "#202225" && janela != null && Equals(janela["width"], 1280), "discord: o resto ficou");
                Confere(a.Le().Estado == Estado.Ativo, "discord: fica Ativo");
                Confere(a.Desfazer().Ok, "discord: desfazer");
                Confere(js.Serialize(Discord.LeJson(cfg)) == antes, "discord: chave que não existia some e o resto fica igual");

                d = Discord.LeJson(cfg);
                d["enableHardwareAcceleration"] = true;
                Discord.GravaJson(cfg, d);
                Confere(Discord.AjusteAceleracao().Aplicar().Ok && Discord.AjusteAceleracao().Desfazer().Ok, "discord: aplicar e desfazer com valor de antes");
                Confere(Equals(Discord.LeJson(cfg)["enableHardwareAcceleration"], true), "discord: volta para true");
                Confere(!File.Exists(cfg + ".sato_fps.tmp"), "discord: sem arquivo temporário sobrando");

                Discord.PastaApp = Path.Combine(pasta, "nada"); Discord.PastaDados = Path.Combine(pasta, "nada");
                Confere(!Discord.Acha().Instalado && Discord.AjusteAceleracao().Le().Estado == Estado.NaoSeAplica, "discord: sem Discord não se aplica");
            }
            finally { Discord.PastaApp = appAntes; Discord.PastaDados = dadosAntes; Discord.NaoMexerNoProcesso = false; }
        }

        [Teste("medidor de FPS: media, 1% low e pausas")]
        static void TesteCalculoFps()
        {
            // 200 FPS (5 ms), com 40 quadros de 20 ms (1,3%), uma pausa de 3 s que fica de fora e eventos fora de ordem
            var t = new List<long>();
            long agora = 0;
            for (int i = 0; i < 2000; i++) { agora += i % 50 == 25 ? 200000 : 50000; t.Add(agora); }
            var parte1 = t.ToList();
            agora += 30000000;
            var parte2 = new List<long>();
            for (int i = 0; i < 1000; i++) { agora += 50000; t.Add(agora); parte2.Add(agora); }
            var embaralhado = t.OrderBy(x => (x / 50000 * 7919) % 1013).ToList();
            ResultadoFps r = MedidorFps.Calcula(new[] { embaralhado });
            Confere(r != null && r.Quadros == 2998, "FPS: conta os quadros sem a pausa (" + (r == null ? "nulo" : r.Quadros.ToString()) + ")");
            Confere(r != null && Math.Abs(r.Segundos - 15.59) < 0.001, "FPS: tempo sem a pausa");
            Confere(r != null && Math.Abs(r.Media - 2998 / 15.59) < 0.01, "FPS: média");
            Confere(r != null && Math.Abs(r.Low1 - 50) < 0.001, "FPS: 1% low pega os quadros lentos");
            Confere(r != null && Math.Abs(r.Pior1 - 50) < 0.001 && Math.Abs(r.Pior01 - 50) < 0.001, "FPS: média do 1% e do 0,1% piores");
            Confere(r != null && r.Engasgos == 40 && Math.Abs(r.Engasgo - 800 / 155.9) < 0.01, "FPS: 40 engasgos de 20 ms (" + (r == null ? "" : r.Engasgos + ", " + r.Engasgo.ToString("0.00") + "%") + ")");
            Confere(MedidorFps.AchaEngasgos(Enumerable.Range(0, 200).Select(i => i == 100 ? 7.5 : 2.5).ToList()).Count == 0, "FPS: 7,5 ms a 400 FPS não conta como engasgo");
            Confere(MedidorFps.AchaEngasgos(Enumerable.Range(0, 200).Select(i => i < 100 ? 4.0 : 9.0).ToList()).Count == 0, "FPS: cena que ficou mais pesada não é engasgo");
            ResultadoFps r2 = MedidorFps.Calcula(new[] { parte1, parte2 });
            Confere(r2 != null && r2.Quadros == 2998 && Math.Abs(r2.Media - r.Media) < 0.001, "FPS: trechos separados dão o mesmo resultado");
            Medida m = Medicao.De(r);
            Confere(m.Media == 192 && m.Low == 50 && m.Segundos == 15, "FPS: arredonda para a planilha");
            Confere(MedidorFps.Calcula(new[] { new List<long> { 0, 50000, 100000 } }) == null, "FPS: poucos quadros, sem resultado");
            // 0,66% de quadros lentos: o 1% low fica nos 200
            t = new List<long>(); agora = 0;
            for (int i = 0; i < 3000; i++) { agora += i % 150 == 75 ? 200000 : 50000; t.Add(agora); }
            Confere(Math.Abs(MedidorFps.Calcula(new[] { t }).Low1 - 200) < 0.001, "FPS: menos de 1% lento não derruba o 1% low");
        }

        [Teste("medicoes por jogo e planilha antiga")]
        static void TesteMedicoesPorJogo()
        {
            File.WriteAllText(Medicao.Csv, "Data;Nota;OC;Segundos;FpsMedio;Fps1Low;UsoGPU\r\n01/12/2026 20:00;antiga;;300;250;120;95\r\n", new UTF8Encoding(true));
            var m = new Medida(); m.Segundos = 600; m.Media = 300; m.Low = 180;
            Medicao.Grava("Valorant", "tela cheia", "", new[] { m }, 88);
            Confere(File.ReadAllLines(Medicao.Csv)[0].EndsWith(";Jogo"), "medições: planilha antiga ganha a coluna Jogo");
            var todas = Medicao.Historico(10);
            Confere(todas.Count == 2 && todas[0].Jogo == "Valorant" && todas[0].FpsMedio == "300" && todas[1].Jogo == "CS2", "medições: a antiga conta como CS2");
            Confere(Medicao.Historico(10, "valorant").Count == 1 && Medicao.Historico(10, "CS2").Count == 1, "medições: filtra por jogo");
            Medicao.Grava("Jogo; com ponto e vírgula", "", "", new[] { m }, null);
            Confere(Medicao.Historico(10)[0].Jogo == "Jogo, com ponto e vírgula" && Medicao.Historico(10)[0].UsoGpu == "", "medições: nome de jogo com ; e sem GPU");
        }

        [Teste("modo jogo do Valorant: o que nunca fecha")]
        static void TesteModoJogoValorant()
        {
            Confere(Jogo.Busca("VALORANT") == Jogo.Valorant && Jogo.Busca("cs2") == Jogo.Cs2 && Jogo.Busca("x") == null, "jogos: busca pelo id");
            Confere(ModoJogo.Bate("RiotClientServices", Jogo.Valorant.Travados) && ModoJogo.Bate("RiotClientCrashHandler", Jogo.Valorant.Travados)
                    && ModoJogo.Bate(Valorant.Processo, Jogo.Valorant.Travados), "valorant: Riot Client e o jogo nunca fecham");
            Confere(!ModoJogo.Bate("steam", Jogo.Valorant.Travados) && ModoJogo.Bate("steam", Jogo.Cs2.Travados), "valorant: a Steam pode fechar; no CS2 não");
            Process[] riot = Process.GetProcessesByName("RiotClientServices");
            foreach (Process p in riot) p.Dispose();
            if (riot.Length == 0) { Console.WriteLine("    (Riot Client fechado: parte da lista pulada)"); return; }
            var cfg = new Config();
            Confere(!ModoJogo.Candidatos(cfg, Jogo.Valorant).Any(c => c.Nome.StartsWith("Riot", StringComparison.OrdinalIgnoreCase)), "valorant: Riot Client fora da lista do modo jogo");
            Confere(ModoJogo.Candidatos(cfg, Jogo.Cs2).Any(c => c.Nome == "RiotClientServices"), "cs2: Riot Client aparece para fechar");
        }
        [Teste("limpeza nova: lista, padroes e programa aberto")]
        static void TesteLimpezaNova()
        {
            var alvos = Limpeza.Alvos();
            Confere(alvos.Select(a => a.Id).Distinct().Count() == alvos.Count, "limpeza: ids sem repetir");
            Confere(alvos.All(a => a.Grupo == Limpeza.Windows || a.Grupo == Limpeza.Placa || a.Grupo == Limpeza.Apps), "limpeza: todo item tem grupo");
            Confere(alvos.Count(a => a.Grupo == Limpeza.Placa) == 2 && alvos.Count(a => a.Grupo == Limpeza.Apps) == 4 && alvos.Count == 16, "limpeza: 16 itens (" + alvos.Count + ")");
            AlvoLimpeza sh = alvos.First(a => a.Id == "shaders");
            Confere(sh.Aviso != null && !sh.Marcado, "shaders: tem aviso e não vem marcado");
            Confere(sh.Locais.Any(l => l.Pasta.EndsWith(@"AMD\DxCache")) && sh.Locais.Any(l => l.Pasta.EndsWith(@"NVIDIA\DXCache"))
                    && sh.Locais.Any(l => l.Pasta.EndsWith(@"Intel\ShaderCache")) && sh.Locais.Any(l => l.Pasta.EndsWith("D3DSCache")), "shaders: AMD, NVIDIA, Intel e DirectX");
            Confere(!alvos.First(a => a.Id == "despejos").Marcado && !alvos.First(a => a.Id == "lixeira").Marcado && !alvos.First(a => a.Id == "componentes").Marcado,
                    "limpeza: despejos, lixeira e componentes não vêm marcados");
            Confere(alvos.Where(a => a.Id == "navegadores" || a.Id == "steam").SelectMany(a => a.Locais).All(l => l.Processo != null), "limpeza: navegadores e Steam checam se estão abertos");
            AlvoLimpeza lix = alvos.First(a => a.Id == "lixeira");
            Limpeza.Mede(lix);
            Confere(lix.Bytes >= 0, "lixeira: mede sem apagar");

            // so os arquivos da raiz que batem com o padrao
            string raiz = Path.Combine(pasta, "padrao");
            Directory.CreateDirectory(Path.Combine(raiz, "sub"));
            foreach (string f in new[] { "a.mdmp", "b.txt", @"sub\c.mdmp" }) File.WriteAllText(Path.Combine(raiz, f), "12345");
            var t = new AlvoLimpeza();
            t.Id = "teste-padrao"; t.Nome = "Teste"; t.Grupo = Limpeza.Windows;
            var lc = new LocalLimpeza(raiz); lc.Padrao = "*.mdmp";
            t.Locais.Add(lc);
            Limpeza.Mede(t);
            Confere(t.Arquivos == 1 && t.Bytes == 5, "padrão: mede só o arquivo da raiz");
            Resultado r = Limpeza.Limpa(t);
            Confere(r.Ok && r.Bytes == 5, "padrão: limpa e conta os bytes");
            Confere(!File.Exists(Path.Combine(raiz, "a.mdmp")) && File.Exists(Path.Combine(raiz, "b.txt")) && File.Exists(Path.Combine(raiz, @"sub\c.mdmp")), "padrão: não mexe no resto");

            // programa aberto: pula
            string cache = Path.Combine(pasta, "cache-app");
            Directory.CreateDirectory(cache);
            File.WriteAllText(Path.Combine(cache, "x.bin"), "abc");
            var t2 = new AlvoLimpeza();
            t2.Id = "teste-aberto"; t2.Nome = "Teste"; t2.Grupo = Limpeza.Apps;
            var lc2 = new LocalLimpeza(cache); lc2.Processo = Process.GetCurrentProcess().ProcessName; lc2.Dono = "App de teste";
            t2.Locais.Add(lc2);
            r = Limpeza.Limpa(t2);
            Confere(!r.Ok && r.Mensagem.Contains("App de teste") && File.Exists(Path.Combine(cache, "x.bin")), "aberto: pula e avisa");
            lc2.Processo = "processo-que-nao-existe-sato";
            r = Limpeza.Limpa(t2);
            Confere(r.Ok && !File.Exists(Path.Combine(cache, "x.bin")), "fechado: limpa");
        }

        [Teste("hibernacao: desligar e desfazer")]
        static void TesteHibernacao()
        {
            Hibernacao.Simula(true);
            try
            {
                Ajuste a = Catalogo.Busca(Limpeza.IdHibernacao);
                Confere(a != null && a.Le().Estado == Estado.Disponivel, "hibernação: disponível quando ligada");
                Confere(a.Descricao.Contains("6,0 GB") || a.Descricao.Contains("6.0 GB"), "hibernação: mostra o tamanho do arquivo");
                Confere(a.Aplicar().Ok && !Hibernacao.Ligada(), "hibernação: desliga");
                Confere(a.Le().Estado == Estado.Ativo, "hibernação: fica Ativo");
                Backup.Carrega();
                Confere(a.Desfazer().Ok && Hibernacao.Ligada(), "hibernação: desfazer liga de novo");
                Confere(!Backup.Tem(a.Id), "hibernação: backup limpo");
                Hibernacao.Simula(false);
                Confere(Limpeza.AjusteHibernacao().Le().Estado == Estado.JaEstava, "hibernação: já desligada = Já estava assim");
            }
            finally { Hibernacao.Simula(null); }
        }
        [Teste("modo hard: pasta do jogo, launcher e o que fica")]
        static void TesteModoHard()
        {
            string valorant = @"C:\Riot Games\VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe";
            string cs2 = @"D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe";
            string solto = @"D:\Jogos\MeuJogo\bin\jogo.exe";
            Confere(ModoHard.Raiz(valorant) == @"C:\Riot Games\VALORANT\", "hard: pasta do Valorant");
            Confere(ModoHard.Raiz(cs2) == @"D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\", "hard: pasta de jogo da Steam");
            Confere(ModoHard.Raiz(solto) == @"D:\Jogos\MeuJogo\bin\", "hard: jogo fora dos launchers usa a pasta do exe");
            Confere(ModoHard.LaunchersDe(cs2).Contains("steam") && !ModoHard.LaunchersDe(cs2).Contains("Riot*"), "hard: jogo da Steam mantém só a Steam");
            Confere(ModoHard.LaunchersDe(valorant).Contains("RiotClient*") && !ModoHard.LaunchersDe(valorant).Contains("steam"), "hard: Valorant mantém o Riot Client");
            Confere(ModoHard.LaunchersDe(solto).Contains("steam") && ModoHard.LaunchersDe(solto).Contains("EpicGamesLauncher"), "hard: jogo desconhecido mantém todos os launchers");
            Confere(ModoHard.NaPastaDeJogos(cs2) && !ModoHard.NaPastaDeJogos(solto), "hard: reconhece pasta de jogos");

            var cfg = new Config();
            var discord = new Candidato(); discord.Nome = "Discord"; discord.Fechar = false;
            var edge = new Candidato(); edge.Nome = "msedge"; edge.Fechar = false;
            Confere(!ModoJogo.VaiFechar(discord, cfg) && !ModoJogo.VaiFechar(edge, cfg), "hard desligado: respeita a lista");
            cfg.Hard = true;
            Confere(ModoJogo.VaiFechar(discord, cfg) && ModoJogo.VaiFechar(edge, cfg), "hard ligado: fecha tudo");
            cfg.HardManterVoz = true;
            Confere(!ModoJogo.VaiFechar(discord, cfg) && ModoJogo.VaiFechar(edge, cfg), "hard com voz: Discord fica, o resto fecha");
            var mesa = new Candidato(); mesa.Nome = "voicemeeter8x64"; mesa.Fechar = true;
            cfg.HardManterVoz = false;
            Confere(!ModoJogo.VaiFechar(mesa, cfg) && ModoHard.SempreFica("DS4Windows") && !ModoHard.SempreFica("msedge"), "hard: som e controle ficam");

            // com os programas abertos agora (so le, nao fecha nada)
            List<JogoAberto> jogos = ModoHard.Jogos();
            Confere(jogos != null && jogos.All(j => j.Processo != "Sato_fps" && j.Processo != "explorer"), "hard: lista de jogos sem o app e sem o Windows");
            var lista = ModoHard.ParaFechar(null, true);
            Confere(!lista.Any(c => ModoJogo.Bate(c.Nome, new[] { "steam", "steamwebhelper", "Riot*", "vgtray", "vgc", "Sato_fps", "EpicGamesLauncher" })), "hard sem jogo: launchers e anti-cheat ficam");
            Confere(lista.Where(c => ModoJogo.EhVoz(c.Nome)).All(c => !c.Fechar), "hard com voz: Discord e TeamSpeak ficam");
            Confere(ModoHard.ParaFechar(null, false).Where(c => ModoJogo.EhVoz(c.Nome)).All(c => c.Fechar), "hard sem voz: Discord fecha");
        }
    }
}
