using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Sato_fps
{
    public class ResultadoFps
    {
        public int Quadros;
        public double Segundos;     // tempo contado (sem pausas, carregamentos e alt-tab)
        public double Media;        // FPS medio
        public double Low1;         // 1% low: FPS do quadro no percentil 99 do tempo de quadro (P1)
        public double Pior1;        // FPS medio do 1% de quadros mais lentos ("1% low average" do CapFrameX)
        public double Pior01;       // o mesmo com o 0,1% mais lento
        public double Engasgo;      // % do tempo em quadros que demoraram mais de 2,5 vezes a media dos vizinhos
        public int Engasgos;        // quantos quadros foram assim
        public long Perdidos;       // eventos que o Windows descartou (se alto, o numero e menos confiavel)
    }

    // Conta os quadros que cada programa mostra pelos eventos "Present" do DirectX 9 a 12,
    // o mesmo metodo do PresentMon. Precisa de administrador. Nao injeta nada no jogo.
    public sealed class MedidorFps : IDisposable
    {
        public const string NomeSessao = "Sato_fps-FPS";
        static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");    // Microsoft-Windows-DXGI
        static readonly Guid D3d9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");    // Microsoft-Windows-D3D9
        const int DxgiData1 = unchecked((int)0xCA11C036), D3d9Data1 = 0x783ACA0A;
        const ulong PalavrasPresent = 0x8000000000000002;   // canal analitico + "Events" (onde ficam os Present)

        // ---- ETW (advapi32) ----
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Retorno(IntPtr evento);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int StartTraceW(out ulong sessao, string nome, IntPtr propriedades);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int ControlTraceW(ulong sessao, string nome, IntPtr propriedades, uint codigo);
        [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong sessao, ref Guid provedor, uint codigo, byte nivel, ulong algumaPalavra, ulong todasPalavras, uint espera, IntPtr parametros);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ulong OpenTraceW(IntPtr arquivo);
        [DllImport("advapi32.dll")] static extern int ProcessTrace(ulong[] leituras, uint quantas, IntPtr inicio, IntPtr fim);
        [DllImport("advapi32.dll")] static extern int CloseTrace(ulong leitura);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr janela, out int pid);

        const ulong Invalido = ulong.MaxValue;
        // x64: EVENT_TRACE_PROPERTIES tem 120 bytes e EVENT_TRACE_LOGFILEW 448
        const int TamPropriedades = 120, TamArquivo = 448;

        ulong sessao, leitura = Invalido;
        IntPtr arquivo = IntPtr.Zero, nomeLeitura = IntPtr.Zero;
        Thread fio;
        Retorno retorno;                                   // guardado: o Windows chama ate o fim
        readonly object trava = new object();
        Dictionary<int, int> porProcesso = new Dictionary<int, int>();
        readonly List<List<long>> trechos = new List<List<long>>();
        List<long> trecho;
        int alvo;
        bool contando;
        long perdidos;
        bool parado;

        public MedidorFps()
        {
            Para(NomeSessao);                               // sobra de uma medicao que nao terminou
            IntPtr p = Propriedades(NomeSessao.Length + 1, 0);
            try
            {
                int rc = StartTraceW(out sessao, NomeSessao, p);
                if (rc != 0) throw new Win32Exception(rc, "não deu para ligar o medidor de FPS (código " + rc + ")");
            }
            finally { Marshal.FreeHGlobal(p); }
            try
            {
                Guid g = Dxgi;
                int rc = EnableTraceEx2(sessao, ref g, 1 /* ENABLE */, 4, PalavrasPresent, 0, 0, IntPtr.Zero);
                if (rc != 0) throw new Win32Exception(rc, "o Windows não ligou os eventos do DirectX (código " + rc + ")");
                g = D3d9;
                EnableTraceEx2(sessao, ref g, 1, 4, PalavrasPresent, 0, 0, IntPtr.Zero);    // DirectX 9: se falhar, segue so com o 10-12

                retorno = Chegou;
                arquivo = Marshal.AllocHGlobal(TamArquivo);
                Zera(arquivo, TamArquivo);
                nomeLeitura = Marshal.StringToHGlobalUni(NomeSessao);
                Marshal.WriteIntPtr(arquivo, 8, nomeLeitura);                                   // LoggerName
                Marshal.WriteInt32(arquivo, 28, 0x00000100 | 0x10000000);                       // REAL_TIME | EVENT_RECORD
                Marshal.WriteIntPtr(arquivo, 424, Marshal.GetFunctionPointerForDelegate(retorno)); // EventRecordCallback
                leitura = OpenTraceW(arquivo);
                if (leitura == Invalido) throw new Win32Exception(Marshal.GetLastWin32Error(), "não deu para ler os eventos do medidor");
                fio = new Thread(() =>
                {
                    try { ProcessTrace(new[] { leitura }, 1, IntPtr.Zero, IntPtr.Zero); }
                    catch (Exception e) { Log.Escreve("fps", "leitura", e.Message); }
                });
                fio.IsBackground = true;
                fio.Priority = ThreadPriority.AboveNormal;    // para nao perder eventos com o jogo usando tudo
                fio.Name = "medidor-fps";
                fio.Start();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static void Zera(IntPtr p, int tamanho) { Marshal.Copy(new byte[tamanho], 0, p, tamanho); }

        // EVENT_TRACE_PROPERTIES seguido do nome da sessao (e do arquivo, para o "parar" devolver)
        static IntPtr Propriedades(int caracteresNome, int caracteresArquivo)
        {
            int total = TamPropriedades + 2 * caracteresNome + 2 * caracteresArquivo;
            IntPtr p = Marshal.AllocHGlobal(total);
            Zera(p, total);
            Marshal.WriteInt32(p, 0, total);                // Wnode.BufferSize
            Marshal.WriteInt32(p, 40, 1);                   // Wnode.ClientContext: relogio de alta precisao
            Marshal.WriteInt32(p, 44, 0x00020000);          // WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 64);                  // BufferSize (KB)
            Marshal.WriteInt32(p, 52, 16);                  // MinimumBuffers
            Marshal.WriteInt32(p, 56, 128);                 // MaximumBuffers
            Marshal.WriteInt32(p, 64, 0x00000100);          // EVENT_TRACE_REAL_TIME_MODE
            Marshal.WriteInt32(p, 68, 1);                   // FlushTimer: 1 s
            Marshal.WriteInt32(p, 116, TamPropriedades);    // LoggerNameOffset
            if (caracteresArquivo > 0) Marshal.WriteInt32(p, 112, TamPropriedades + 2 * caracteresNome);   // LogFileNameOffset
            return p;
        }

        // Para a sessao pelo nome. Devolve os eventos perdidos (ou -1 se ela nao existia).
        public static long Para(string nome)
        {
            IntPtr p = Propriedades(1024, 1024);
            try
            {
                int rc = ControlTraceW(0, nome, p, 1 /* EVENT_TRACE_CONTROL_STOP */);
                if (rc != 0) return -1;
                return (uint)Marshal.ReadInt32(p, 88) + (uint)Marshal.ReadInt32(p, 100);   // EventsLost + RealTimeBuffersLost
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        void Chegou(IntPtr e)
        {
            // EVENT_RECORD (x64): ProcessId 12, TimeStamp 16 (FILETIME), ProviderId 24, EventDescriptor.Id 40
            int provedor = Marshal.ReadInt32(e, 24);
            int id = (ushort)Marshal.ReadInt16(e, 40);
            bool quadro = provedor == DxgiData1 ? (id == 42 || id == 55) : provedor == D3d9Data1 && id == 1;
            if (!quadro) return;
            int pid = Marshal.ReadInt32(e, 12);
            long quando = Marshal.ReadInt64(e, 16);
            lock (trava)
            {
                int n; porProcesso.TryGetValue(pid, out n); porProcesso[pid] = n + 1;
                if (contando && pid == alvo) trecho.Add(quando);
            }
        }

        // Quadros por processo desde a ultima chamada (para achar o jogo)
        public Dictionary<int, int> Contagem()
        {
            lock (trava)
            {
                var c = porProcesso;
                porProcesso = new Dictionary<int, int>();
                return c;
            }
        }

        public int Alvo { get { lock (trava) return alvo; } }

        public void MudaAlvo(int pid)
        {
            lock (trava) { alvo = pid; contando = false; trechos.Clear(); trecho = null; }
        }

        // Liga e desliga a contagem (o jogo em primeiro plano ou nao). Cada vez que liga, comeca um trecho novo.
        public bool Contando
        {
            get { lock (trava) return contando; }
            set
            {
                lock (trava)
                {
                    if (value && !contando) { trecho = new List<long>(); trechos.Add(trecho); }
                    contando = value;
                }
            }
        }

        // Copia das horas dos quadros, para guardar a partida
        public List<List<long>> Trechos() { lock (trava) return trechos.Select(t => t.ToList()).ToList(); }

        public ResultadoFps Resultado()
        {
            List<List<long>> copia;
            lock (trava) copia = trechos.Select(t => t.ToList()).ToList();
            ResultadoFps r = Calcula(copia);
            if (r != null) r.Perdidos = perdidos;
            return r;
        }

        // Intervalos acima de 1 s sao carregamento ou pausa e ficam de fora.
        public static ResultadoFps Calcula(IEnumerable<List<long>> trechosEm100ns)
        {
            var ms = new List<double>();
            double tempoEngasgo = 0; int engasgos = 0;
            foreach (List<long> t in trechosEm100ns)
            {
                t.Sort();       // os eventos de varios processadores podem chegar fora de ordem
                var q = new List<double>();
                for (int i = 1; i < t.Count; i++)
                {
                    double d = (t[i] - t[i - 1]) / 10000.0;
                    if (d > 0 && d <= 1000) q.Add(d);
                }
                foreach (int i in AchaEngasgos(q)) { tempoEngasgo += q[i]; engasgos++; }
                ms.AddRange(q);
            }
            if (ms.Count < 100) return null;
            double total = ms.Sum();
            ms.Sort();
            double p99 = ms[Math.Max(0, (int)Math.Ceiling(ms.Count * 0.99) - 1)];
            var r = new ResultadoFps();
            r.Quadros = ms.Count;
            r.Segundos = total / 1000.0;
            r.Media = ms.Count / r.Segundos;
            r.Low1 = 1000.0 / p99;
            r.Pior1 = MediaDosPiores(ms, 0.01);
            r.Pior01 = MediaDosPiores(ms, 0.001);
            r.Engasgos = engasgos;
            r.Engasgo = tempoEngasgo / total * 100;
            return r;
        }

        // 1000 / media dos tempos do pior 1% (ou 0,1%). A lista ja vem em ordem crescente.
        static double MediaDosPiores(List<double> emOrdem, double fracao)
        {
            int n = Math.Max(1, (int)Math.Round(emOrdem.Count * fracao));
            return 1000.0 / emOrdem.Skip(emOrdem.Count - n).Average();
        }

        // Quadros que demoraram mais de 2,5 vezes a media dos vizinhos (9 antes e 9 depois) e pelo menos 8 ms:
        // sem o minimo, a 300 FPS uma variacao que ninguem ve contaria como engasgo.
        public static List<int> AchaEngasgos(List<double> ms)
        {
            var l = new List<int>();
            const int lado = 9;
            double soma = 0; int de = 0, ate = 0;       // janela [de, ate)
            for (int i = 0; i < ms.Count; i++)
            {
                while (ate < ms.Count && ate <= i + lado) soma += ms[ate++];
                while (de < i - lado) soma -= ms[de++];
                int n = ate - de - 1;
                if (n < 4) continue;
                double vizinhos = (soma - ms[i]) / n;
                if (ms[i] > 8 && ms[i] > 2.5 * vizinhos) l.Add(i);
            }
            return l;
        }

        public static int PidEmPrimeiroPlano()
        {
            IntPtr j = GetForegroundWindow();
            if (j == IntPtr.Zero) return 0;
            int pid; GetWindowThreadProcessId(j, out pid);
            return pid;
        }

        public void Dispose()
        {
            if (parado) return;
            parado = true;
            long p = sessao != 0 ? Para(NomeSessao) : -1;
            if (p > 0) perdidos = p;
            if (leitura != Invalido) { CloseTrace(leitura); leitura = Invalido; }
            if (fio != null) fio.Join(3000);
            if (arquivo != IntPtr.Zero) { Marshal.FreeHGlobal(arquivo); arquivo = IntPtr.Zero; }
            if (nomeLeitura != IntPtr.Zero) { Marshal.FreeHGlobal(nomeLeitura); nomeLeitura = IntPtr.Zero; }
        }

        // ---- achar o jogo sem saber o nome (medicao de qualquer jogo) ----
        static readonly string[] NaoSaoJogos = {
            "explorer", "dwm", "msedge", "msedgewebview2", "chrome", "firefox", "opera", "opera_gx", "brave", "vivaldi",
            "Discord*", "steamwebhelper", "steam", "EpicGamesLauncher", "EpicWebHelper", "Riot Client", "RiotClient*",
            "Battle.net", "EADesktop", "EALauncher", "GalaxyClient", "upc", "Sato_fps", Sistema.MeuNome, "obs64", "obs32", "Spotify", "Teams", "ms-teams",
            "Code", "devenv", "claude", "vlc", "mpc-hc64", "PotPlayerMini64", "TextInputHost", "ApplicationFrameHost", "SearchHost",
            "StartMenuExperienceHost", "ShellExperienceHost", "RadeonSoftware", "NVIDIA app", "nvcontainer" };

        public static bool NaoEJogo(string nome) { return ModoJogo.Bate(nome, NaoSaoJogos); }

        // Um processo conta como jogo se esta em primeiro plano mostrando 30+ quadros por segundo
        // e nao e navegador, launcher, video ou o proprio Windows.
        public static bool PareceJogo(int pid, int quadrosPorSegundo)
        {
            if (pid <= 4 || quadrosPorSegundo < 30) return false;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    if (ModoJogo.Bate(p.ProcessName, NaoSaoJogos)) return false;
                    string caminho = ModoJogo.CaminhoProcesso(pid);
                    string w = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
                    return caminho == null || !caminho.StartsWith(w, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        public static string NomeDoJogo(int pid)
        {
            try
            {
                string caminho = ModoJogo.CaminhoProcesso(pid);
                if (caminho != null)
                {
                    var v = FileVersionInfo.GetVersionInfo(caminho);
                    if (!string.IsNullOrWhiteSpace(v.ProductName) && v.ProductName.Length <= 40) return v.ProductName.Trim();
                    if (!string.IsNullOrWhiteSpace(v.FileDescription) && v.FileDescription.Length <= 40) return v.FileDescription.Trim();
                    return Path.GetFileNameWithoutExtension(caminho);
                }
                using (Process p = Process.GetProcessById(pid)) return p.ProcessName;
            }
            catch { return "Jogo"; }
        }
    }
}
