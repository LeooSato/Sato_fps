using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace Sato_fps
{
    public static class Sistema
    {
        public const string NomeMutex = "Local\\Sato_fps_janela";

        // Nos testes tudo que nao e registro (servicos, energia, bcdedit, efeitos) vira de mentira
        public static bool Simulado;

        static bool? admin;
        // Nome do processo do app. Quem baixa duas vezes fica com "Sato_fps (1).exe", entao nao da para fixar "Sato_fps".
        public static readonly string MeuNome = NomeDoProcesso();
        static string NomeDoProcesso() { using (Process p = Process.GetCurrentProcess()) return p.ProcessName; }
        public static bool EhDoApp(string processo)
        {
            return string.Equals(processo, "Sato_fps", StringComparison.OrdinalIgnoreCase) || string.Equals(processo, MeuNome, StringComparison.OrdinalIgnoreCase);
        }

        public static bool EhAdmin
        {
            get
            {
                if (!admin.HasValue)
                    admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
                return admin.Value;
            }
        }

        // Mensagem quando o app foi aberto por outra conta (UAC com outro administrador); senao null
        public static string UsuarioDiferente;

        public static void Inicia()
        {
            UsuarioDiferente = null;
            if (Simulado) return;
            string logado = UsuarioDaSessao();
            string eu = WindowsIdentity.GetCurrent().Name;
            if (!string.IsNullOrEmpty(logado) && !string.Equals(logado, eu, StringComparison.OrdinalIgnoreCase))
                UsuarioDiferente = "o app foi aberto pela conta " + eu + ", mas quem está usando o PC é " + logado +
                                   ". Os ajustes de usuário iriam para a conta errada. Abra o Sato_fps pela conta " + logado + ".";
        }

        public static string Bloqueio(Ajuste a)
        {
            if (Simulado) return null;
            if (!EhAdmin) return "Abra o Sato_fps como administrador para mudar isto.";
            if (UsuarioDiferente != null && a.MexeNoUsuario()) return "Não mudei: " + UsuarioDiferente;
            return null;
        }

        public static string Explica(Exception e)
        {
            if (e is UnauthorizedAccessException || e is System.Security.SecurityException) return "sem permissão (precisa de administrador)";
            var w = e as Win32Exception;
            if (w != null && w.NativeErrorCode == 5) return "o Windows negou o acesso";
            if (w != null && w.NativeErrorCode == 1060) return "o serviço não existe neste PC";
            return e.Message;
        }

        // ---- versao do Windows ----
        static int build;
        public static int Build
        {
            get
            {
                if (build == 0)
                {
                    int b;
                    int.TryParse(Registro.LeTexto(Raiz.HKLM, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber") ?? "", out b);
                    build = b > 0 ? b : Environment.OSVersion.Version.Build;
                }
                return build;
            }
            set { build = value; }
        }
        public static bool Win11 { get { return Build >= 22000; } }

        public static string Versao()
        {
            const string k = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            string nome = Registro.LeTexto(Raiz.HKLM, k, "ProductName") ?? "Windows";
            if (Win11) nome = nome.Replace("Windows 10", "Windows 11");
            string versao = Registro.LeTexto(Raiz.HKLM, k, "DisplayVersion") ?? Registro.LeTexto(Raiz.HKLM, k, "ReleaseId") ?? "";
            return (nome + " " + versao).Trim() + " (build " + Build + ")";
        }

        // ---- boot ----
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        public static DateTime Boot { get { return DateTime.Now - TimeSpan.FromMilliseconds(GetTickCount64()); } }

        // ---- conta logada na sessao ----
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool WTSQuerySessionInformation(IntPtr servidor, int sessao, int classe, out IntPtr buffer, out int bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);

        static string InfoSessao(int classe)
        {
            IntPtr buf; int bytes;
            if (!WTSQuerySessionInformation(IntPtr.Zero, -1, classe, out buf, out bytes)) return null;
            try { return Marshal.PtrToStringUni(buf); } finally { WTSFreeMemory(buf); }
        }

        public static string UsuarioDaSessao()
        {
            string usuario = InfoSessao(5), dominio = InfoSessao(7);    // WTSUserName, WTSDomainName
            if (string.IsNullOrEmpty(usuario)) return null;
            return string.IsNullOrEmpty(dominio) ? usuario : dominio + "\\" + usuario;
        }

        // ---- programas de linha de comando ----
        public static string Executa(string exe, string argumentos, out int codigo, int msLimite)
        {
            var psi = new ProcessStartInfo(exe, argumentos);
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            var oem = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            psi.StandardOutputEncoding = oem; psi.StandardErrorEncoding = oem;
            using (Process p = Process.Start(psi))
            {
                var erro = p.StandardError.ReadToEndAsync();
                string saida = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(msLimite)) { try { p.Kill(); } catch { } codigo = -1; return saida; }
                codigo = p.ExitCode;
                return saida + erro.Result;
            }
        }

        // ---- ponto de restauracao ----
        public static string CriaPontoRestauracao(string descricao)
        {
            if (Simulado) return null;
            try
            {
                using (var mc = new ManagementClass(new ManagementScope(@"\\.\root\default"), new ManagementPath("SystemRestore"), null))
                {
                    ManagementBaseObject entrada = mc.GetMethodParameters("CreateRestorePoint");
                    entrada["Description"] = descricao;
                    entrada["RestorePointType"] = 12;     // MODIFY_SETTINGS
                    entrada["EventType"] = 100;           // BEGIN_SYSTEM_CHANGE
                    ManagementBaseObject saida = mc.InvokeMethod("CreateRestorePoint", entrada, null);
                    uint rc = Convert.ToUInt32(saida["ReturnValue"]);
                    if (rc == 0) return null;
                    if (rc == 1058 || rc == 0x80070422) return "a Proteção do Sistema está desligada neste PC";
                    return "o Windows recusou (código " + rc + ")";
                }
            }
            catch (Exception e) { return Explica(e); }
        }

        // ---- BitLocker no disco do Windows: 1 ligado, 0 desligado, -1 nao deu para saber ----
        public static int BitLocker()
        {
            if (Simulado) return 0;
            try
            {
                string disco = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
                var escopo = new ManagementScope(@"\\.\root\CIMV2\Security\MicrosoftVolumeEncryption");
                var consulta = new ObjectQuery("SELECT ProtectionStatus, ConversionStatus FROM Win32_EncryptableVolume WHERE DriveLetter = '" + disco + "'");
                using (var busca = new ManagementObjectSearcher(escopo, consulta))
                {
                    foreach (ManagementObject v in busca.Get())
                    {
                        uint protecao = Convert.ToUInt32(v["ProtectionStatus"] ?? 2u);
                        uint conversao = Convert.ToUInt32(v["ConversionStatus"] ?? 0u);
                        if (protecao == 1 || conversao != 0) return 1;
                        return protecao == 0 ? 0 : -1;
                    }
                }
                return 0;
            }
            catch (ManagementException e)
            {
                return e.ErrorCode == ManagementStatus.InvalidNamespace ? 0 : -1;   // Windows sem BitLocker
            }
            catch { return -1; }
        }

        // ---- reinicia uma placa de rede (o mesmo que o Restart-NetAdapter do Windows). null = deu certo ----
        public static string ReiniciaPlacaDeRede(string id)
        {
            Guid g;
            if (!Guid.TryParse(id, out g)) return "identificador estranho";
            try
            {
                var consulta = new ObjectQuery("SELECT * FROM MSFT_NetAdapter WHERE InterfaceGuid = '" + g.ToString("B").ToUpperInvariant() + "'");
                using (var busca = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\StandardCimv2"), consulta))
                    foreach (ManagementObject placa in busca.Get())
                        using (ManagementBaseObject saida = placa.InvokeMethod("Restart", null, null))
                        {
                            uint rc = Convert.ToUInt32(saida["ReturnValue"]);
                            if (rc != 0) return "o Windows recusou (código " + rc + ")";
                        }
                return null;        // placa que nao esta mais no PC: nada a reiniciar
            }
            catch (Exception e) { return Explica(e); }
        }

        // ---- avisa os programas que uma configuracao mudou ----
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SendMessageTimeout(IntPtr janela, uint msg, IntPtr w, string l, uint flags, uint ms, out IntPtr resultado);

        public static void AvisaMudancas()
        {
            if (Simulado) return;
            foreach (string area in new[] { null, "Policy", "TraySettings", "ImmersiveColorSet", "WindowMetrics" })
            {
                IntPtr r;
                SendMessageTimeout((IntPtr)0xFFFF, 0x001A, IntPtr.Zero, area, 0x0002 /* SMTO_ABORTIFHUNG */, 1000, out r);
            }
        }

        // Abre um programa como a pessoa logada, sem administrador (o app roda elevado).
        // O explorer.exe entrega o pedido para a area de trabalho, que nao e elevada; argumentos vao num atalho.
        public static void AbreComoUsuario(string caminho, string argumentos)
        {
            string alvo = caminho;
            if (!string.IsNullOrEmpty(argumentos) || !caminho.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                alvo = Path.Combine(Path.GetTempPath(), "Sato_fps-" + Path.GetFileNameWithoutExtension(caminho) + ".lnk");
                CriaAtalho(alvo, caminho, argumentos, Path.GetDirectoryName(caminho), null, null);
            }
            PeloExplorer(alvo);
        }

        // steam://, com.epicgames.launcher:// ou shell:AppsFolder\...
        public static void AbreEnderecoComoUsuario(string endereco)
        {
            if (endereco.StartsWith("steam:", StringComparison.OrdinalIgnoreCase) || endereco.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) { PeloExplorer(endereco); return; }
            // os outros tem "?" e "&": vao num .url, do mesmo jeito que os atalhos que os proprios launchers criam
            string arq = Path.Combine(Path.GetTempPath(), "Sato_fps-abrir.url");
            File.WriteAllText(arq, "[InternetShortcut]\r\nURL=" + endereco + "\r\n", Encoding.ASCII);
            PeloExplorer(arq);
        }

        static void PeloExplorer(string alvo)
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + alvo + "\"");
            psi.UseShellExecute = false;
            Process.Start(psi).Dispose();
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arquivo, int tamanho, IntPtr dados, uint opcoes);
            void GetIDList(out IntPtr lista);
            void SetIDList(IntPtr lista);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder texto, int tamanho);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string texto);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pasta, int tamanho);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pasta);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder argumentos, int tamanho);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string argumentos);
            void GetHotkey(out short tecla);
            void SetHotkey(short tecla);
            void GetShowCmd(out int modo);
            void SetShowCmd(int modo);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arquivo, int tamanho, out int indice);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string arquivo, int indice);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pasta, uint reservado);
            void Resolve(IntPtr janela, uint opcoes);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string arquivo);
        }

        public static void CriaAtalho(string arquivo, string alvo, string argumentos, string pasta, string icone, string descricao)
        {
            object o = new ShellLink();
            try
            {
                var l = (IShellLinkW)o;
                l.SetPath(alvo);
                l.SetArguments(argumentos ?? "");
                if (pasta != null) l.SetWorkingDirectory(pasta);
                if (icone != null) l.SetIconLocation(icone, 0);
                if (descricao != null) l.SetDescription(descricao);
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)o).Save(arquivo, true);
            }
            finally { Marshal.ReleaseComObject(o); }
        }

        // Para os testes e para saber se um atalho e nosso: { alvo, argumentos }
        public static string[] LeAtalho(string arquivo)
        {
            object o = new ShellLink();
            try
            {
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)o).Load(arquivo, 0);
                var l = (IShellLinkW)o;
                var a = new StringBuilder(1024); var b = new StringBuilder(1024);
                l.GetPath(a, a.Capacity, IntPtr.Zero, 0); l.GetArguments(b, b.Capacity);
                return new[] { a.ToString(), b.ToString() };
            }
            finally { Marshal.ReleaseComObject(o); }
        }
    }

    // ---- Diagnostico de Memoria do Windows ----
    public class ResultadoMemoria
    {
        public DateTime Quando;
        public int Codigo;
        public string Texto, Tipo;      // Tipo: verde, rosa, ambar, neutro (cores dos selos)
    }

    public static class TesteMemoria
    {
        // O resultado aparece no log Sistema depois do reinicio
        public static ResultadoMemoria Ultimo()
        {
            try
            {
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName,
                    "*[System[Provider[@Name='Microsoft-Windows-MemoryDiagnostics-Results']]]");
                q.ReverseDirection = true;
                using (var leitor = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
                {
                    for (int i = 0; i < 20; i++)
                    {
                        using (var e = leitor.ReadEvent())
                        {
                            if (e == null) return null;
                            ResultadoMemoria r = Explica(e.Id);
                            if (r == null) continue;
                            r.Quando = e.TimeCreated ?? DateTime.MinValue;
                            return r;
                        }
                    }
                }
            }
            catch (Exception e) { Log.Escreve("memoria", "ler", e.Message); }
            return null;
        }

        public static ResultadoMemoria Explica(int codigo)
        {
            var r = new ResultadoMemoria();
            r.Codigo = codigo;
            switch (codigo)
            {
                case 1101: case 1201: r.Texto = "sem erros"; r.Tipo = "verde"; break;
                case 1102: case 1202: r.Texto = "achou erros na memória"; r.Tipo = "rosa"; break;
                case 1103: r.Texto = "cancelado antes de terminar"; r.Tipo = "neutro"; break;
                case 1104: r.Texto = "não conseguiu terminar"; r.Tipo = "ambar"; break;
                default: return null;
            }
            return r;
        }

        // Abre o Diagnostico de Memoria do Windows, que pergunta se reinicia agora ou no proximo boot
        public static void Agenda()
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "mdsched.exe"));
            psi.UseShellExecute = false;
            Process.Start(psi).Dispose();
        }
    }

    // ---- bcdedit (configuracao de boot) ----
    public static class Bcd
    {
        static Dictionary<string, string> falsos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static void LimpaSimulacao() { falsos.Clear(); }

        static string Exe { get { return Path.Combine(Environment.SystemDirectory, "bcdedit.exe"); } }

        static string Roda(string argumentos)
        {
            int codigo;
            string saida = Sistema.Executa(Exe, argumentos, out codigo, 20000);
            if (codigo != 0) throw new InvalidOperationException("bcdedit " + argumentos + " falhou: " + saida.Trim());
            return saida;
        }

        public static string Le(string elemento)
        {
            if (Sistema.Simulado) { string v; return falsos.TryGetValue(elemento, out v) ? v : null; }
            foreach (string linha in Roda("/enum {current}").Split('\n'))
            {
                string l = linha.Trim();
                if (l.StartsWith(elemento + " ", StringComparison.OrdinalIgnoreCase))
                    return l.Substring(elemento.Length).Trim();
            }
            return null;
        }

        public static void Define(string elemento, string valor)
        {
            if (Sistema.Simulado) { falsos[elemento] = valor; return; }
            Roda("/set {current} " + elemento + " " + valor);
        }

        public static void Apaga(string elemento)
        {
            if (Sistema.Simulado) { falsos.Remove(elemento); return; }
            Roda("/deletevalue {current} " + elemento);
        }

        // o bcdedit pode responder traduzido
        public static bool EhSim(string v)
        {
            if (v == null) return false;
            switch (v.Trim().ToLowerInvariant())
            {
                case "yes": case "sim": case "ja": case "oui": case "sí": case "si": case "true": case "on": case "1": case "да": case "是": return true;
                default: return false;
            }
        }
    }

    // ---- SystemParametersInfo (efeitos visuais, mouse) ----
    public static class Spi
    {
        static Dictionary<uint, int> falsos = new Dictionary<uint, int>();
        static int[] mouseFalso = { 6, 10, 1 };
        public static void LimpaSimulacao() { falsos.Clear(); mouseFalso = new[] { 6, 10, 1 }; }

        const uint GRAVA_E_AVISA = 0x01 | 0x02;    // SPIF_UPDATEINIFILE | SPIF_SENDCHANGE

        [StructLayout(LayoutKind.Sequential)]
        struct InfoAnimacao { public uint Tamanho; public int Minimizar; }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        static extern bool SPI(uint acao, uint ui, ref int pv, uint flags);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        static extern bool SPI(uint acao, uint ui, IntPtr pv, uint flags);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        static extern bool SPI(uint acao, uint ui, int[] pv, uint flags);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        static extern bool SPI(uint acao, uint ui, ref InfoAnimacao pv, uint flags);

        // Liga/desliga em que o valor vai no pvParam (a maioria)
        public static bool Le(uint pegar, uint chaveSimulacao)
        {
            if (Sistema.Simulado) { int f; return falsos.TryGetValue(chaveSimulacao, out f) ? f != 0 : true; }
            int v = 0;
            if (!SPI(pegar, 0, ref v, 0)) throw new Win32Exception();
            return v != 0;
        }

        public static void Define(uint mudar, bool ligado, bool noUiParam)
        {
            if (Sistema.Simulado) { falsos[mudar] = ligado ? 1 : 0; return; }
            bool ok = noUiParam ? SPI(mudar, ligado ? 1u : 0u, IntPtr.Zero, GRAVA_E_AVISA)
                                : SPI(mudar, 0, (IntPtr)(ligado ? 1 : 0), GRAVA_E_AVISA);
            if (!ok) throw new Win32Exception();
        }

        // Animar janelas ao minimizar e maximizar
        public static bool LeAnimacaoJanela()
        {
            if (Sistema.Simulado) { int f; return falsos.TryGetValue(0x0049, out f) ? f != 0 : true; }
            var a = new InfoAnimacao(); a.Tamanho = 8;
            if (!SPI(0x0048, 8, ref a, 0)) throw new Win32Exception();
            return a.Minimizar != 0;
        }

        public static void DefineAnimacaoJanela(bool ligado)
        {
            if (Sistema.Simulado) { falsos[0x0049] = ligado ? 1 : 0; return; }
            var a = new InfoAnimacao(); a.Tamanho = 8; a.Minimizar = ligado ? 1 : 0;
            if (!SPI(0x0049, 8, ref a, GRAVA_E_AVISA)) throw new Win32Exception();
        }

        // Aceleracao do mouse: {limite1, limite2, velocidade}
        public static int[] LeMouse()
        {
            if (Sistema.Simulado) return (int[])mouseFalso.Clone();
            var v = new int[3];
            if (!SPI(0x0003, 0, v, 0)) throw new Win32Exception();
            return v;
        }

        public static void DefineMouse(int[] v)
        {
            if (Sistema.Simulado) { mouseFalso = (int[])v.Clone(); return; }
            if (!SPI(0x0004, 0, v, 0x02)) throw new Win32Exception();   // so avisa: o registro ja foi gravado
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TeclasFlags { public uint Tamanho; public int Flags; }                                 // STICKYKEYS e TOGGLEKEYS
        [StructLayout(LayoutKind.Sequential)]
        struct TeclasFiltro { public uint Tamanho; public int Flags, Espera, Atraso, Repete, Salto; }  // FILTERKEYS

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        static extern bool SPI(uint acao, uint ui, ref TeclasFlags pv, uint flags);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        static extern bool SPI(uint acao, uint ui, ref TeclasFiltro pv, uint flags);

        // Atalho de um recurso do teclado na sessao aberta (o registro ja foi gravado): muda so o bit do atalho
        public static void DefineAtalho(string recurso, bool ligado)
        {
            if (Sistema.Simulado) return;
            if (recurso == "Keyboard Response")
            {
                var f = new TeclasFiltro(); f.Tamanho = 24;
                if (!SPI(0x0032, 24, ref f, 0)) throw new Win32Exception();
                f.Flags = ligado ? f.Flags | OpAtalho.Atalho : f.Flags & ~OpAtalho.Atalho;
                if (!SPI(0x0033, 24, ref f, 0x02)) throw new Win32Exception();
                return;
            }
            uint pegar = recurso == "StickyKeys" ? 0x003Au : 0x0034u;       // SPI_GETSTICKYKEYS / SPI_GETTOGGLEKEYS; o SET e o seguinte
            var t = new TeclasFlags(); t.Tamanho = 8;
            if (!SPI(pegar, 8, ref t, 0)) throw new Win32Exception();
            t.Flags = ligado ? t.Flags | OpAtalho.Atalho : t.Flags & ~OpAtalho.Atalho;
            if (!SPI(pegar + 1, 8, ref t, 0x02)) throw new Win32Exception();
        }

        public static void DefineAtrasoMenu(int ms)
        {
            if (Sistema.Simulado) { falsos[0x006B] = ms; return; }
            SPI(0x006B, (uint)ms, IntPtr.Zero, 0x02);
        }
    }
}
