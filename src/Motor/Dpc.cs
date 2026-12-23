using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Sato_fps
{
    // Uma rotina de driver que segurou um nucleo: DPC (tarefa adiada) ou ISR (interrupcao)
    public struct EventoDpc
    {
        public bool Isr;
        public ulong Rotina;        // endereco no kernel: diz de qual driver ela e
        public double Us;           // quanto durou, em microssegundos
    }

    public class ModuloKernel
    {
        public ulong Inicio, Tamanho;       // Tamanho 0 = nao se sabe
        public string Caminho;
    }

    public class ContaRotina
    {
        public long Vezes, Longas, MuitoLongas;     // acima do recomendado / 1 ms ou mais
        public double Total, Pior;
    }

    public class DriverDpc
    {
        public string Arquivo, Nome, Dica;
        public long Vezes, Longas, MuitoLongas;
        public double TotalUs, PiorUs;
        public bool PiorFoiIsr;
    }

    public class ResultadoDpc
    {
        public DateTime Quando;
        public double Segundos, ParteCpu;           // ParteCpu: % do tempo de todos os nucleos
        public long Vezes, Longas, MuitoLongas, Perdidos;
        public double PiorDpcUs, PiorIsrUs;
        public List<DriverDpc> Drivers;             // do que mais segurou para o que menos segurou
        public Nivel Estado;
        public string Titulo, Texto, Fazer;
    }

    // Teste de travadinhas: ouve por 30 s os eventos de DPC e ISR do Windows (ETW) e aponta os drivers mais lentos.
    // E o mesmo dado do LatencyMon e do Windows Performance Analyzer. Precisa de administrador; nao instala nada.
    public static class Dpc
    {
        public const string NomeSessao = "Sato_fps-DPC";
        public const int Segundos = 30;

        // Limites da Microsoft: DPC ate 100 us e ISR ate 25 us e o recomendado para drivers;
        // a partir de 1 ms (1000 us) a rotina ja costuma causar falha no som.
        public const double DpcRecomendado = 100, IsrRecomendado = 25, Limite = 1000;

        public static ResultadoDpc Ultimo;          // fica ate fechar o app

        // ================= leitura dos eventos =================
        static readonly long[] PerfInfo = Metades("ce1dbfb4-137e-4da6-87b0-3f59aa102cbc"), ImageLoad = Metades("2cb15d1d-5fc1-11d2-abe1-00a0c911f518");

        static long[] Metades(string guid)
        {
            byte[] b = new Guid(guid).ToByteArray();
            return new[] { BitConverter.ToInt64(b, 0), BitConverter.ToInt64(b, 8) };
        }

        static bool Vem(IntPtr e, long[] provedor) { return Marshal.ReadInt64(e, 24) == provedor[0] && Marshal.ReadInt64(e, 32) == provedor[1]; }

        // EVENT_RECORD (x64): TimeStamp 16, ProviderId 24, Opcode 45, UserDataLength 86, UserData 96.
        // DPC (66, 68, 69, 70) e ISR (50, 67, 95) comecam iguais: hora de inicio (8 bytes) e endereco da rotina (8 bytes).
        // As duas horas vem do mesmo relogio (QPC, sem converter), entao a diferenca e a duracao.
        public static bool LeEvento(IntPtr e, long frequencia, out EventoDpc ev)
        {
            ev = new EventoDpc();
            if (!Vem(e, PerfInfo)) return false;
            byte op = Marshal.ReadByte(e, 45);
            bool isr = op == 50 || op == 67 || op == 95;
            if (!isr && op != 66 && op != 68 && op != 69 && op != 70) return false;
            IntPtr d = Marshal.ReadIntPtr(e, 96);
            if (d == IntPtr.Zero || (ushort)Marshal.ReadInt16(e, 86) < 16) return false;
            double us = (Marshal.ReadInt64(e, 16) - Marshal.ReadInt64(d, 0)) * 1e6 / frequencia;
            if (us < 0 || us > 5e6) return false;           // relogio mexido (suspensao) ou evento estragado
            ev.Isr = isr; ev.Us = us; ev.Rotina = (ulong)Marshal.ReadInt64(d, 8);
            return true;
        }

        // Image_Load (x64): ImageBase 0, ImageSize 8, FileName 56. 3 = ja estava carregado, 10 = carregou agora.
        public static ModuloKernel LeModulo(IntPtr e)
        {
            if (!Vem(e, ImageLoad)) return null;
            byte op = Marshal.ReadByte(e, 45);
            int n = (ushort)Marshal.ReadInt16(e, 86);
            IntPtr d = Marshal.ReadIntPtr(e, 96);
            if ((op != 3 && op != 10) || d == IntPtr.Zero || n < 60) return null;
            var m = new ModuloKernel(); m.Inicio = (ulong)Marshal.ReadInt64(d, 0); m.Tamanho = (ulong)Marshal.ReadInt64(d, 8);
            if (m.Inicio < MetadeKernel) return null;       // programa comum, nao driver
            m.Caminho = Marshal.PtrToStringUni(new IntPtr(d.ToInt64() + 56), (n - 56) / 2).Split('\0')[0];
            return m.Caminho == "" ? null : m;
        }

        const ulong MetadeKernel = 0xFFFF800000000000;

        // ================= conta =================
        // Soma por rotina, sem guardar evento por evento: sao dezenas de milhares por segundo
        public class Soma
        {
            public readonly Dictionary<ulong, ContaRotina> Dpcs = new Dictionary<ulong, ContaRotina>(), Isrs = new Dictionary<ulong, ContaRotina>();

            public void Junta(EventoDpc e)
            {
                var d = e.Isr ? Isrs : Dpcs;
                ContaRotina c;
                if (!d.TryGetValue(e.Rotina, out c)) d[e.Rotina] = c = new ContaRotina();
                c.Vezes++; c.Total += e.Us;
                if (e.Us > c.Pior) c.Pior = e.Us;
                if (e.Us > (e.Isr ? IsrRecomendado : DpcRecomendado)) c.Longas++;
                if (e.Us >= Limite) c.MuitoLongas++;
            }
        }

        public static ModuloKernel Acha(List<ModuloKernel> emOrdem, ulong endereco)
        {
            int de = 0, ate = emOrdem.Count - 1, achado = -1;
            while (de <= ate)
            {
                int meio = (de + ate) / 2;
                if (emOrdem[meio].Inicio <= endereco) { achado = meio; de = meio + 1; } else ate = meio - 1;
            }
            if (achado < 0) return null;
            ModuloKernel m = emOrdem[achado];
            return m.Tamanho > 0 && endereco >= m.Inicio + m.Tamanho ? null : m;
        }

        public static ResultadoDpc Calcula(Soma s, IEnumerable<ModuloKernel> modulos, double segundos, int nucleos, long perdidos)
        {
            var ordem = modulos.OrderBy(m => m.Inicio).ToList();
            var porArquivo = new Dictionary<string, DriverDpc>(StringComparer.OrdinalIgnoreCase);
            var r = new ResultadoDpc(); r.Quando = DateTime.Now; r.Segundos = segundos; r.Perdidos = Math.Max(0, perdidos);
            double total = 0;
            foreach (bool isr in new[] { false, true })
                foreach (var par in isr ? s.Isrs : s.Dpcs)
                {
                    ContaRotina c = par.Value;
                    ModuloKernel m = Acha(ordem, par.Key);
                    string arquivo = m == null ? "" : Path.GetFileName(m.Caminho);
                    DriverDpc d;
                    if (!porArquivo.TryGetValue(arquivo, out d))
                    {
                        porArquivo[arquivo] = d = new DriverDpc();
                        d.Arquivo = arquivo;
                        Descreve(d, m == null ? null : m.Caminho);
                    }
                    d.Vezes += c.Vezes; d.Longas += c.Longas; d.MuitoLongas += c.MuitoLongas; d.TotalUs += c.Total;
                    if (c.Pior > d.PiorUs) { d.PiorUs = c.Pior; d.PiorFoiIsr = isr; }
                    r.Vezes += c.Vezes; r.Longas += c.Longas; r.MuitoLongas += c.MuitoLongas; total += c.Total;
                    if (isr) r.PiorIsrUs = Math.Max(r.PiorIsrUs, c.Pior); else r.PiorDpcUs = Math.Max(r.PiorDpcUs, c.Pior);
                }
            r.Drivers = porArquivo.Values.OrderByDescending(d => d.MuitoLongas > 0).ThenByDescending(d => d.PiorUs).ToList();
            r.ParteCpu = segundos <= 0 || nucleos <= 0 ? 0 : total / (segundos * 1e6 * nucleos) * 100;
            Conclui(r);
            return r;
        }

        // Um pico sozinho pode ser qualquer coisa (o Windows salvando algo, um USB acordando): so a repeticao pesa
        static void Conclui(ResultadoDpc r)
        {
            string seg = Math.Round(r.Segundos) + " segundos";
            if (r.Vezes == 0) { r.Estado = Nivel.SemLeitura; r.Titulo = "O Windows não mandou nenhum evento"; r.Texto = "O teste não mediu nada desta vez. Tente de novo."; return; }
            DriverDpc pior = r.Drivers[0];
            string quem = pior.Nome + (pior.Arquivo == "" ? "" : " (" + pior.Arquivo + ")");
            if (r.MuitoLongas == 0)
            {
                r.Estado = Nivel.Bom; r.Titulo = "Nenhum driver segurou o processador";
                r.Texto = "Em " + seg + ", o mais demorado foi " + quem + ", com " + Ms(pior.PiorUs) + ". Só a partir de 1 ms costuma dar para sentir.";
            }
            else if (r.MuitoLongas < 3)
            {
                r.Estado = Nivel.Bom; r.Titulo = r.MuitoLongas == 1 ? "Um pico isolado" : "Dois picos isolados";
                r.Texto = "Em " + seg + ", " + quem + " chegou a " + Ms(pior.PiorUs) + ". Um pico sozinho não quer dizer defeito: acontece em PC saudável.";
                r.Fazer = "Repita o teste. Se o mesmo driver aparecer sempre, aí vale mexer nele.";
            }
            else
            {
                r.Estado = Nivel.Atencao; r.Titulo = r.MuitoLongas.ToString("#,0", Br) + " pausas de 1 ms ou mais";
                r.Texto = "Em " + seg + ", quem mais segurou o processador foi " + quem + ", com até " + Ms(pior.PiorUs) + ". Isso pode virar estalo no som e travadinha no jogo.";
                r.Fazer = "Repita o teste para confirmar. Se der o mesmo driver: " + pior.Dica;
            }
            if (r.Perdidos > 0) r.Texto += " O Windows perdeu " + r.Perdidos.ToString("#,0", Br) + " eventos, então pode ter faltado algum pico.";
        }

        static readonly System.Globalization.CultureInfo Br = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

        public static string Ms(double us) { return (us / 1000).ToString(us < 10 ? "0.000" : us < 10000 ? "0.00" : "0.0", Br) + " ms"; }

        // ---- quem e cada driver, para quem nao conhece o nome do arquivo ----
        const string DicaGeral = "instale a versão mais nova dele pelo site da placa-mãe ou do aparelho.";

        static readonly string[][] Conhecidos = {
            new[] { @"^(nvlddmkm|amdkmdag|atikmdag|amdkmdap|igdkmd\w*|igfx\w*)", "Driver da placa de vídeo", "instale o driver de vídeo de novo, com a opção de instalação limpa." },
            new[] { @"^(dxgkrnl|dxgmms\d)", "Vídeo do Windows (DirectX)", "costuma ser o driver de vídeo por trás. Instale ele de novo, com a opção de instalação limpa." },
            new[] { @"^(ndis|tcpip|netio|afd|rt\d+\w*|rtw\w*|rtl\w*|e1\w*|e2\w*|netwtw\w*|netwbw\w*|mt7\w*|mtk\w*|qcwlan\w*|athw\w*|bcm\w*|wfplwfs|killer\w*)\.sys", "Rede", "instale o driver de rede do site da placa-mãe. No Wi-Fi, teste também com cabo." },
            new[] { @"^(usbxhci|usbport|usbhub\w*|ucx\w*|usbccgp|hidusb|hidclass|amdxhc\w*|iusb\w*)", "USB", "tire os aparelhos USB um por um e repita o teste. Troque de porta o que fizer diferença." },
            new[] { @"^(hdaudbus|hdaudio|portcls|ks|rtkvhd\w*|usbaudio\w*|nvhda\w*|atihd\w*|amdhd\w*)", "Som", "instale o driver de som da placa-mãe e desligue as saídas de som que não usa." },
            new[] { @"^(storport|stornvme|storahci|disk|classpnp|iastor\w*|rcraid|amd_sata|ntfs|fltmgr|volsnap)", "Disco", "instale o driver do chipset e o firmware do SSD pelo site do fabricante." },
            new[] { @"^(acpi|intelppm|amdppm|processr)", "Energia e placa-mãe", "atualize a BIOS e o driver do chipset pelo site da placa-mãe." },
            new[] { @"^(wdf01000|wdfldr)", "Base usada por outros drivers", "é um driver usando esta base do Windows. Tire os aparelhos USB um por um e repita o teste." },
            new[] { @"^(ntoskrnl|ntkrnl\w*|hal|win32k\w*|clock\w*)", "Núcleo do Windows", "feche os programas que ficam abertos com o Windows e repita. Quase sempre é outro driver pedindo o trabalho." },
        };

        static void Descreve(DriverDpc d, string caminho)
        {
            d.Dica = DicaGeral;
            if (d.Arquivo == "") { d.Nome = "Driver não identificado"; d.Dica = "o Windows não disse qual é. Reinicie e repita o teste."; return; }
            foreach (string[] c in Conhecidos)
                if (Regex.IsMatch(d.Arquivo, c[0], RegexOptions.IgnoreCase)) { d.Nome = c[1]; d.Dica = c[2]; return; }
            d.Nome = d.Arquivo;
            try
            {
                string real = CaminhoReal(caminho);
                if (!File.Exists(real)) return;
                var v = FileVersionInfo.GetVersionInfo(real);
                string nome = string.IsNullOrWhiteSpace(v.FileDescription) ? v.CompanyName : v.FileDescription;
                if (!string.IsNullOrWhiteSpace(nome) && nome.Length <= 60) d.Nome = nome.Trim();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // "\SystemRoot\System32\drivers\x.sys" ou "\Device\HarddiskVolume3\Windows\..." para o caminho comum
        public static string CaminhoReal(string c)
        {
            string w = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
            foreach (string inicio in new[] { @"\SystemRoot\", @"\Windows\" })
            {
                int i = c.IndexOf(inicio, StringComparison.OrdinalIgnoreCase);
                if (i >= 0) return w + c.Substring(i + inicio.Length);
            }
            return c.StartsWith(@"\??\") ? c.Substring(4) : c;
        }

        // ================= a sessao =================
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Retorno(IntPtr evento);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int StartTraceW(out ulong sessao, string nome, IntPtr propriedades);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int ControlTraceW(ulong sessao, string nome, IntPtr propriedades, uint codigo);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ulong OpenTraceW(IntPtr arquivo);
        [DllImport("advapi32.dll")] static extern int ProcessTrace(ulong[] leituras, uint quantas, IntPtr inicio, IntPtr fim);
        [DllImport("advapi32.dll")] static extern int CloseTrace(ulong leitura);

        // Por que o teste nao pode rodar agora (null = pode)
        public static string Impedimento()
        {
            if (!Sistema.EhAdmin) return "O Windows só entrega estes dados para administrador. Feche o Sato_fps e abra de novo com o botão direito, em Executar como administrador.";
            return JogoOuMedicao();
        }

        // Com jogo aberto o teste nao roda: nada de sessao do kernel ao lado de anti-cheat, e o jogo mudaria o resultado
        public static string JogoOuMedicao()
        {
            JogoAberto j = ModoHard.Jogos().FirstOrDefault(x => x.Provavel);
            if (j != null) return "Feche o jogo antes (" + j.Nome + ").";
            if (Dados.Pasta != null && File.Exists(ModoJogo.ArquivoSessao)) return "O modo jogo está ligado. Faça o teste depois de jogar.";
            return MedirQualquer.Atual() != null ? "O medidor de FPS está ligado. Espere ele terminar." : null;
        }

        // Bloqueia ate o fim: chame de outro fio. progresso vai de 0 a 1.
        public static ResultadoDpc Mede(int segundos, Action<double> progresso, CancellationToken cancela)
        {
            string motivo = Impedimento();
            if (motivo != null) throw new InvalidOperationException(motivo);
            Para();                                         // sobra de um teste que nao terminou
            var soma = new Soma();
            var modulos = new Dictionary<ulong, ModuloKernel>();
            object trava = new object();
            long freq = Stopwatch.Frequency, perdidos = 0;
            ulong sessao, leitura = ulong.MaxValue;
            IntPtr arquivo = IntPtr.Zero, nome = IntPtr.Zero;
            Thread fio = null;
            Retorno retorno = e =>
            {
                EventoDpc ev; ModuloKernel m;
                lock (trava)
                {
                    if (LeEvento(e, freq, out ev)) soma.Junta(ev);
                    else if ((m = LeModulo(e)) != null) modulos[m.Inicio] = m;
                }
            };
            EventHandler aoSair = (s, e) => Para();         // fechou o app no meio: a sessao nao pode ficar ligada
            IntPtr p = Propriedades();
            try
            {
                int rc = StartTraceW(out sessao, NomeSessao, p);
                if (rc != 0) throw new Win32Exception(rc, rc == 5 ? "o Windows só deixa administrador fazer este teste" : "não deu para ligar o teste (código " + rc + ")");
            }
            finally { Marshal.FreeHGlobal(p); }
            AppDomain.CurrentDomain.ProcessExit += aoSair;
            var relogio = Stopwatch.StartNew();
            double medido;
            try
            {
                arquivo = Marshal.AllocHGlobal(448);        // EVENT_TRACE_LOGFILEW
                Marshal.Copy(new byte[448], 0, arquivo, 448);
                nome = Marshal.StringToHGlobalUni(NomeSessao);
                Marshal.WriteIntPtr(arquivo, 8, nome);                                              // LoggerName
                Marshal.WriteInt32(arquivo, 28, 0x00000100 | 0x00001000 | 0x10000000);              // REAL_TIME | RAW_TIMESTAMP | EVENT_RECORD
                Marshal.WriteIntPtr(arquivo, 424, Marshal.GetFunctionPointerForDelegate(retorno));  // EventRecordCallback
                leitura = OpenTraceW(arquivo);
                if (leitura == ulong.MaxValue) throw new Win32Exception(Marshal.GetLastWin32Error(), "não deu para ler os eventos do teste");
                ulong l = leitura;
                fio = new Thread(() =>
                {
                    try { ProcessTrace(new[] { l }, 1, IntPtr.Zero, IntPtr.Zero); }
                    catch (Exception e) { Log.Escreve("travadinhas", "leitura", e.Message); }
                });
                fio.IsBackground = true; fio.Name = "travadinhas";
                fio.Start();

                long proximaConferida = 10000;
                while (relogio.ElapsedMilliseconds < segundos * 1000L)
                {
                    if (cancela.WaitHandle.WaitOne(250)) cancela.ThrowIfCancellationRequested();
                    if (progresso != null) progresso(Math.Min(1, relogio.ElapsedMilliseconds / (segundos * 1000.0)));
                    if (relogio.ElapsedMilliseconds < proximaConferida) continue;
                    proximaConferida += 10000;
                    motivo = JogoOuMedicao();
                    if (motivo != null) throw new InvalidOperationException("O teste parou. " + motivo);
                }
            }
            finally
            {
                medido = relogio.Elapsed.TotalSeconds;
                perdidos = Para();
                AppDomain.CurrentDomain.ProcessExit -= aoSair;
                // com a sessao parada o ProcessTrace entrega o que falta e termina sozinho
                if (fio != null && !fio.Join(5000)) { CloseTrace(leitura); fio.Join(3000); }
                else if (leitura != ulong.MaxValue) CloseTrace(leitura);
                if (arquivo != IntPtr.Zero) Marshal.FreeHGlobal(arquivo);
                if (nome != IntPtr.Zero) Marshal.FreeHGlobal(nome);
                GC.KeepAlive(retorno);
            }
            lock (trava)
            {
                var lista = modulos.Values.ToList();
                var ordem = lista.OrderBy(m => m.Inicio).ToList();
                if (soma.Dpcs.Keys.Concat(soma.Isrs.Keys).Any(a => Acha(ordem, a) == null))
                    lista.AddRange(DriversCarregados().Where(m => !modulos.ContainsKey(m.Inicio)));
                Ultimo = Calcula(soma, lista, medido, Environment.ProcessorCount, perdidos);
            }
            Log.Escreve("travadinhas", Ultimo.Drivers.Count == 0 ? "" : Ultimo.Drivers[0].Arquivo, Ultimo.Titulo);
            return Ultimo;
        }

        // EVENT_TRACE_PROPERTIES (120 bytes no x64) seguido dos nomes. Sessao propria do Windows 8 em diante:
        // nao toma o lugar do "NT Kernel Logger", que outros programas usam.
        static IntPtr Propriedades()
        {
            const int nomes = 2 * 1024, total = 120 + 2 * nomes;
            IntPtr p = Marshal.AllocHGlobal(total);
            Marshal.Copy(new byte[total], 0, p, total);
            int nucleos = Environment.ProcessorCount;
            Marshal.WriteInt32(p, 0, total);
            Marshal.Copy(new Guid("6f0f0d53-5a0b-4c0e-9a51-7d1c2b7f64e1").ToByteArray(), 0, new IntPtr(p.ToInt64() + 24), 16);     // Wnode.Guid: so desta sessao
            Marshal.WriteInt32(p, 40, 1);                                   // ClientContext: QPC
            Marshal.WriteInt32(p, 44, 0x00020000);                          // WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 128);                                 // BufferSize (KB)
            Marshal.WriteInt32(p, 52, Math.Max(32, nucleos * 4));           // MinimumBuffers: de dentro de uma interrupcao o Windows nao cria buffer novo
            Marshal.WriteInt32(p, 56, Math.Max(64, nucleos * 8));           // MaximumBuffers
            Marshal.WriteInt32(p, 64, 0x02000000 | 0x00000100);             // SYSTEM_LOGGER_MODE | REAL_TIME_MODE
            Marshal.WriteInt32(p, 68, 1);                                   // FlushTimer: 1 s
            Marshal.WriteInt32(p, 72, 0x00000004 | 0x00000020 | 0x00000040);// EnableFlags: IMAGE_LOAD | DPC | INTERRUPT
            Marshal.WriteInt32(p, 112, 120 + nomes);                        // LogFileNameOffset
            Marshal.WriteInt32(p, 116, 120);                                // LoggerNameOffset
            return p;
        }

        // Para a sessao pelo nome. Devolve os eventos perdidos (-1 = ela nao existia).
        public static long Para()
        {
            IntPtr p = Propriedades();
            try { return ControlTraceW(0, NomeSessao, p, 1) == 0 ? (uint)Marshal.ReadInt32(p, 88) + (long)(uint)Marshal.ReadInt32(p, 100) : -1; }
            finally { Marshal.FreeHGlobal(p); }
        }

        // ---- plano B para achar o driver pelo endereco ----
        [DllImport("psapi.dll", SetLastError = true)] static extern bool EnumDeviceDrivers([Out] IntPtr[] bases, int bytes, out int precisa);
        [DllImport("psapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int GetDeviceDriverFileNameW(IntPtr inicio, StringBuilder nome, int tamanho);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr processo, uint acesso, out IntPtr token);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LookupPrivilegeValueW(string sistema, string nome, out long luid);
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct TOKEN_PRIVILEGES { public int Quantos; public long Luid; public int Atributos; }
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr token, bool todos, ref TOKEN_PRIVILEGES novo, int tamanho, IntPtr antes, IntPtr tamAntes);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        // Do Windows 11 24H2 em diante, os enderecos so vem com o SeDebugPrivilege ligado (o administrador ja tem, desligado).
        // Fica ligado so durante esta leitura.
        static List<ModuloKernel> DriversCarregados()
        {
            var l = new List<ModuloKernel>();
            IntPtr token;
            if (!OpenProcessToken(GetCurrentProcess(), 0x28 /* ADJUST | QUERY */, out token)) return l;
            var t = new TOKEN_PRIVILEGES(); t.Quantos = 1;
            try
            {
                if (LookupPrivilegeValueW(null, "SeDebugPrivilege", out t.Luid)) { t.Atributos = 2; AdjustTokenPrivileges(token, false, ref t, 0, IntPtr.Zero, IntPtr.Zero); }
                var b = new IntPtr[4096]; int precisa;
                if (!EnumDeviceDrivers(b, b.Length * IntPtr.Size, out precisa)) return l;
                foreach (IntPtr i in b.Take(precisa / IntPtr.Size).Where(x => (ulong)x.ToInt64() >= MetadeKernel))
                {
                    var n = new StringBuilder(520);
                    if (GetDeviceDriverFileNameW(i, n, n.Capacity) == 0) continue;
                    var m = new ModuloKernel(); m.Inicio = (ulong)i.ToInt64(); m.Caminho = n.ToString();
                    l.Add(m);
                }
            }
            finally
            {
                t.Atributos = 0; AdjustTokenPrivileges(token, false, ref t, 0, IntPtr.Zero, IntPtr.Zero);
                CloseHandle(token);
            }
            return l;
        }
    }
}
