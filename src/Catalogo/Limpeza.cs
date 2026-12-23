using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Sato_fps
{
    // Um lugar para limpar: a pasta inteira, ou so os arquivos da raiz que batem com o padrao
    public class LocalLimpeza
    {
        public string Pasta, Padrao;
        public string Processo, Dono;      // precisa estar fechado (se aberto, este lugar e pulado)
        public LocalLimpeza(string pasta) { Pasta = pasta; }
    }

    public class AlvoLimpeza
    {
        public string Id, Grupo, Nome, Descricao;
        public string Aviso;                // aparece no item e na confirmacao (engasgo, chamada cai...)
        public List<LocalLimpeza> Locais = new List<LocalLimpeza>();
        public int Horas;                   // so apaga o que tem mais que isso (0 = tudo)
        public bool PrecisaAdmin;
        public bool Marcado;                // marcado por padrao
        public bool SemMedida;              // DNS e componentes do Windows: nao tem tamanho para mostrar
        public long Bytes;                  // -1 = nao deu para medir
        public int Arquivos;
        public string Pasta { get { return Locais.Count == 0 ? null : Locais[0].Pasta; } }
    }

    // Limpeza nao tem como desfazer: a tela pede confirmacao e diz isso
    public static class Limpeza
    {
        public const string Windows = "Windows", Placa = "Placa de vídeo", Apps = "Jogos e apps";

        static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        static string Roaming { get { return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); } }
        static string Comum { get { return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); } }
        static string PastaWindows { get { return Environment.GetFolderPath(Environment.SpecialFolder.Windows); } }
        static string LocalLow { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"AppData\LocalLow"); } }

        public static List<AlvoLimpeza> Alvos()
        {
            string w = PastaWindows;
            var l = new List<AlvoLimpeza>();
            AlvoLimpeza a;

            // ---- Windows ----
            a = Novo(l, "temp-usuario", Windows, "Temporários da sua conta", "Arquivos de instaladores e programas, com mais de 24 horas.", false, true);
            a.Horas = 24; a.Locais.Add(new LocalLimpeza(Path.GetTempPath()));
            a = Novo(l, "temp-windows", Windows, "Temporários do Windows", "A pasta Temp do Windows, com mais de 24 horas.", true, true);
            a.Horas = 24; a.Locais.Add(new LocalLimpeza(Path.Combine(w, "Temp")));
            a = Novo(l, "update", Windows, "Downloads do Windows Update", "Instaladores de atualizações já baixados. O Windows baixa de novo se precisar.", true, true);
            a.Locais.Add(new LocalLimpeza(Path.Combine(w, @"SoftwareDistribution\Download")));
            a = Novo(l, "entrega", Windows, "Cache de otimização de entrega", "Atualizações guardadas para passar a outros PCs. O Windows baixa de novo se precisar.", true, true);
            a.Locais.Add(new LocalLimpeza(PastaEntrega));
            a = Novo(l, "componentes", Windows, "Versões antigas de atualizações", "Limpeza dos componentes do Windows (WinSxS), a mesma da Limpeza de Disco.", true, false);
            a.SemMedida = true;
            a.Aviso = "Leva de 5 a 15 minutos. Depois disso não dá para desinstalar as atualizações que já estão instaladas.";
            a = Novo(l, "logs-windows", Windows, "Logs do Windows", "Registros de instalação de atualizações (CBS e DISM), com mais de 24 horas.", true, true);
            a.Horas = 24; a.Locais.Add(new LocalLimpeza(Path.Combine(w, @"Logs\CBS"))); a.Locais.Add(new LocalLimpeza(Path.Combine(w, @"Logs\DISM")));
            a = Novo(l, "despejos", Windows, "Despejos de travamento", "Arquivos que programas e o Windows deixam quando fecham com erro.", true, false);
            a.Aviso = "Se o PC trava, reinicia sozinho ou o driver de vídeo cai, guarde estes arquivos: eles mostram a causa.";
            a.Locais.Add(new LocalLimpeza(Path.Combine(Local, "CrashDumps")));
            a.Locais.Add(new LocalLimpeza(Path.Combine(Local, @"Microsoft\Windows\WER")));
            a.Locais.Add(new LocalLimpeza(Path.Combine(Comum, @"Microsoft\Windows\WER\ReportArchive")));
            a.Locais.Add(new LocalLimpeza(Path.Combine(Comum, @"Microsoft\Windows\WER\ReportQueue")));
            a.Locais.Add(new LocalLimpeza(Path.Combine(w, "Minidump")));
            a.Locais.Add(new LocalLimpeza(Path.Combine(w, "LiveKernelReports")));
            a.Locais.Add(Arquivos(w, "MEMORY.DMP"));
            string steam = PastaSteam();
            if (steam != null) a.Locais.Add(new LocalLimpeza(Path.Combine(steam, "dumps")));
            Cs2Info cs = null;
            try { cs = Cs2Config.Acha(); } catch { }
            if (cs != null && cs.Exe != null) a.Locais.Add(Arquivos(Path.GetDirectoryName(cs.Exe), "*.mdmp"));
            a = Novo(l, "miniaturas", Windows, "Miniaturas do Explorer", "Imagens pequenas de fotos e vídeos. O Explorer refaz quando abrir a pasta.", false, true);
            a.Locais.Add(Arquivos(Path.Combine(Local, @"Microsoft\Windows\Explorer"), "thumbcache_*.db"));
            a = Novo(l, "lixeira", Windows, "Lixeira", "Esvazia a Lixeira de todos os discos.", false, false);
            a.Aviso = "Apaga de vez o que está na Lixeira.";
            a = Novo(l, "dns", Windows, "Cache de DNS", "Esquece os endereços de sites guardados. Ajuda quando um site ou servidor muda de endereço.", false, false);
            a.SemMedida = true;

            // ---- placa de video ----
            a = Novo(l, "shaders", Placa, "Cache de shaders", "Efeitos dos jogos já montados pela placa de vídeo (AMD, NVIDIA, Intel) e pelo DirectX.", false, false);
            a.Aviso = "Não dá FPS: os jogos engasgam nas primeiras partidas até montar tudo de novo. Vale depois de atualizar o driver ou quando um jogo começa a engasgar ou fechar sozinho. Feche os jogos antes.";
            foreach (string p in PastasShaders()) a.Locais.Add(new LocalLimpeza(p));
            a = Novo(l, "driver-instalador", Placa, "Restos do instalador do driver", "Arquivos que o instalador da AMD ou da NVIDIA extraiu para instalar. O driver continua.", true, true);
            a.Horas = 24;       // instalacao em andamento extrai agora: fica
            a.Locais.Add(new LocalLimpeza(Path.Combine(Path.GetPathRoot(w), "AMD")));
            a.Locais.Add(new LocalLimpeza(Path.Combine(Path.GetPathRoot(w), "NVIDIA")));
            a.Locais.Add(new LocalLimpeza(Path.Combine(Comum, @"NVIDIA Corporation\Downloader")));

            // ---- jogos e apps ----
            a = Novo(l, "steam", Apps, "Caches da Steam", "Cache do navegador da Steam, páginas baixadas, logs. Não mexe em jogos nem em downloads.", false, true);
            a.Aviso = "Se a Steam estiver aberta, este item é pulado. Feche em Steam > Sair.";
            if (steam != null)
                foreach (string p in new[] { Path.Combine(Local, @"Steam\htmlcache"), Path.Combine(steam, @"appcache\httpcache"), Path.Combine(steam, "logs") })
                {
                    var lc = new LocalLimpeza(p);
                    lc.Processo = "steam"; lc.Dono = "Steam";
                    a.Locais.Add(lc);
                }
            a = Novo(l, "discord", Apps, "Cache do Discord", "Imagens e vídeos já vistos. Não mexe no login nem nas configurações.", false, false);
            a.Aviso = "O Discord fecha e abre de novo. Se você estiver numa chamada, ela cai.";
            foreach (string d in new[] { "discord", "discordptb", "discordcanary" })
                foreach (string s in new[] { "Cache", "Code Cache", "GPUCache" })
                    a.Locais.Add(new LocalLimpeza(Path.Combine(Roaming, d + "\\" + s)));
            a = Novo(l, "navegadores", Apps, "Cache dos navegadores", "Edge, Chrome, Brave, Opera e Firefox. Logins, senhas e histórico ficam.", false, true);
            a.Aviso = "Navegador aberto é pulado. O Edge às vezes fica rodando escondido: feche pelo ícone perto do relógio.";
            a.Locais.AddRange(CachesNavegadores());
            a = Novo(l, "logs-jogos", Apps, "Logs dos jogos", "Registros do Valorant e do Riot Client.", false, true);
            a.Horas = 1;
            a.Locais.Add(new LocalLimpeza(Path.Combine(Local, @"VALORANT\Saved\Logs")));
            a.Locais.Add(new LocalLimpeza(Path.Combine(Local, @"Riot Games\Riot Client\Logs")));
            return l;
        }

        static AlvoLimpeza Novo(List<AlvoLimpeza> l, string id, string grupo, string nome, string desc, bool admin, bool marcado)
        {
            var a = new AlvoLimpeza();
            a.Id = id; a.Grupo = grupo; a.Nome = nome; a.Descricao = desc; a.PrecisaAdmin = admin; a.Marcado = marcado;
            l.Add(a);
            return a;
        }

        static LocalLimpeza Arquivos(string pasta, string padrao)
        {
            var lc = new LocalLimpeza(pasta);
            lc.Padrao = padrao;
            return lc;
        }

        public static AlvoLimpeza Busca(string id) { return Alvos().FirstOrDefault(a => a.Id == id); }

        static string PastaEntrega
        {
            get { return Path.Combine(PastaWindows, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"); }
        }

        public static string PastaSteam()
        {
            string s = Registro.LeTexto(Raiz.HKCU, @"Software\Valve\Steam", "SteamPath")
                    ?? Registro.LeTexto(Raiz.HKLM, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
            if (s == null) return null;
            s = s.Replace('/', '\\');
            return Directory.Exists(s) ? s : null;
        }

        // Caches de shader de cada fabricante e do DirectX
        public static List<string> PastasShaders()
        {
            var l = new List<string>();
            foreach (string s in new[] { "DxCache", "DxcCache", "DX9Cache", "VkCache", "GLCache", "OglCache" }) l.Add(Path.Combine(Local, @"AMD\" + s));
            l.Add(Path.Combine(Local, @"NVIDIA\DXCache"));
            l.Add(Path.Combine(Local, @"NVIDIA\GLCache"));
            l.Add(Path.Combine(LocalLow, @"NVIDIA\PerDriverVersion\DXCache"));
            l.Add(Path.Combine(LocalLow, @"NVIDIA\PerDriverVersion\GLCache"));
            l.Add(Path.Combine(Comum, @"NVIDIA Corporation\NV_Cache"));
            l.Add(Path.Combine(Path.GetTempPath(), @"NVIDIA Corporation\NV_Cache"));
            l.Add(Path.Combine(LocalLow, @"Intel\ShaderCache"));
            l.Add(Path.Combine(Local, "D3DSCache"));
            return l;
        }

        // Cache, Code Cache e GPUCache de cada perfil dos navegadores Chromium, e o cache2 do Firefox
        static List<LocalLimpeza> CachesNavegadores()
        {
            var l = new List<LocalLimpeza>();
            var chromium = new[] {
                new[] { @"Microsoft\Edge\User Data", "msedge", "Edge" },
                new[] { @"Google\Chrome\User Data", "chrome", "Chrome" },
                new[] { @"BraveSoftware\Brave-Browser\User Data", "brave", "Brave" } };
            foreach (string[] n in chromium)
            {
                string dados = Path.Combine(Local, n[0]);
                if (!Directory.Exists(dados)) continue;
                var perfis = new List<string>();
                try { perfis = Directory.GetDirectories(dados).Where(d => { string x = Path.GetFileName(d); return x == "Default" || x.StartsWith("Profile ") || x == "Guest Profile"; }).ToList(); } catch { }
                foreach (string perfil in perfis)
                    foreach (string s in new[] { "Cache", "Code Cache", "GPUCache" }) l.Add(Navegador(Path.Combine(perfil, s), n[1], n[2]));
                l.Add(Navegador(Path.Combine(dados, "ShaderCache"), n[1], n[2]));
                l.Add(Navegador(Path.Combine(dados, "GrShaderCache"), n[1], n[2]));
            }
            foreach (string opera in new[] { "Opera Stable", "Opera GX Stable" })
            {
                string p = Path.Combine(Local, @"Opera Software\" + opera);
                foreach (string s in new[] { "Cache", "Code Cache", "GPUCache" }) l.Add(Navegador(Path.Combine(p, s), "opera", "Opera"));
            }
            string ff = Path.Combine(Local, @"Mozilla\Firefox\Profiles");
            if (Directory.Exists(ff))
            {
                try { foreach (string perfil in Directory.GetDirectories(ff)) l.Add(Navegador(Path.Combine(perfil, "cache2"), "firefox", "Firefox")); } catch { }
            }
            return l;
        }

        static LocalLimpeza Navegador(string pasta, string processo, string dono)
        {
            var lc = new LocalLimpeza(pasta);
            lc.Processo = processo; lc.Dono = dono;
            return lc;
        }

        static DateTime Limite(AlvoLimpeza a) { return a.Horas <= 0 ? DateTime.MaxValue : DateTime.Now.AddHours(-a.Horas); }

        // ---- medir ----
        public static void Mede(AlvoLimpeza a)
        {
            a.Bytes = 0; a.Arquivos = 0;
            if (a.SemMedida) return;
            if (a.Id == "lixeira") { MedeLixeira(a); return; }
            if (a.Id == "entrega" && !Sistema.EhAdmin && !Sistema.Simulado) { a.Bytes = -1; return; }
            foreach (LocalLimpeza lc in a.Locais) Percorre(lc, Limite(a), false, ref a.Bytes, ref a.Arquivos);
        }

        [StructLayout(LayoutKind.Sequential)]       // x64: alinhamento de 8, como no shellapi.h
        struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, int flags);

        static void MedeLixeira(AlvoLimpeza a)
        {
            var i = new SHQUERYRBINFO();
            i.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
            if (SHQueryRecycleBin(null, ref i) != 0) { a.Bytes = -1; return; }
            a.Bytes = i.i64Size; a.Arquivos = (int)Math.Min(int.MaxValue, i.i64NumItems);
        }

        // Apaga arquivos mais velhos que o limite. Arquivo em uso fica (o Windows nao deixa apagar).
        public static void LimpaPasta(string pasta, DateTime limite, out long bytes, out int arquivos)
        {
            bytes = 0; arquivos = 0;
            Percorre(new LocalLimpeza(pasta), limite, true, ref bytes, ref arquivos);
        }

        static void Percorre(LocalLimpeza lc, DateTime limite, bool apagar, ref long bytes, ref int arquivos)
        {
            if (lc.Pasta == null || !Directory.Exists(lc.Pasta)) return;
            try { if ((new DirectoryInfo(lc.Pasta).Attributes & FileAttributes.ReparsePoint) != 0) return; } catch { return; }
            if (lc.Padrao != null)
            {
                string[] arqs;
                try { arqs = Directory.GetFiles(lc.Pasta, lc.Padrao, SearchOption.TopDirectoryOnly); } catch { return; }
                foreach (string arq in arqs) Arquivo(arq, limite, apagar, ref bytes, ref arquivos);
                return;
            }
            Percorre(lc.Pasta, limite, apagar, ref bytes, ref arquivos);
        }

        static void Percorre(string pasta, DateTime limite, bool apagar, ref long bytes, ref int arquivos)
        {
            string[] arqs, subs;
            try { arqs = Directory.GetFiles(pasta); subs = Directory.GetDirectories(pasta); }
            catch { return; }
            foreach (string arq in arqs) Arquivo(arq, limite, apagar, ref bytes, ref arquivos);
            foreach (string sub in subs)
            {
                try
                {
                    var di = new DirectoryInfo(sub);
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;     // nao segue atalhos de pasta
                    Percorre(sub, limite, apagar, ref bytes, ref arquivos);
                    if (apagar && di.GetFileSystemInfos().Length == 0 && di.LastWriteTime < limite) di.Delete();
                }
                catch { }
            }
        }

        static void Arquivo(string arq, DateTime limite, bool apagar, ref long bytes, ref int arquivos)
        {
            try
            {
                var fi = new FileInfo(arq);
                if (fi.LastWriteTime >= limite || fi.CreationTime >= limite) return;   // instalador recem-extraido tem data antiga de modificacao
                long tam = fi.Length;
                if (apagar)
                {
                    if ((fi.Attributes & FileAttributes.ReadOnly) != 0) fi.Attributes &= ~FileAttributes.ReadOnly;
                    fi.Delete();
                }
                bytes += tam; arquivos++;
            }
            catch { }
        }

        public static bool Aberto(string processo)
        {
            if (string.IsNullOrEmpty(processo)) return false;
            Process[] p = Process.GetProcessesByName(processo);
            foreach (Process x in p) x.Dispose();
            return p.Length > 0;
        }

        // ---- limpar ----
        [DllImport("dnsapi.dll")] static extern bool DnsFlushResolverCache();

        public static Resultado Limpa(AlvoLimpeza a)
        {
            if (a.PrecisaAdmin && !Sistema.EhAdmin && !Sistema.Simulado) return Resultado.Falha("Abra o Sato_fps como administrador para limpar " + a.Nome.ToLowerInvariant() + ".");
            long bytes = 0; int arquivos = 0;
            var pulados = new List<string>();
            try
            {
                switch (a.Id)
                {
                    case "dns":
                        if (!DnsFlushResolverCache()) return Resultado.Falha("O Windows não limpou o cache de DNS.");
                        Log.Escreve("limpeza", a.Id, "ok");
                        return Resultado.Sucesso("Cache de DNS limpo.");
                    case "lixeira":
                        Mede(a);
                        bytes = Math.Max(0, a.Bytes); arquivos = a.Arquivos;
                        if (arquivos > 0)
                        {
                            int r = SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);   // sem confirmacao, sem barra, sem som
                            if (r != 0 && r != unchecked((int)0x8000FFFF)) return Resultado.Falha("O Windows não esvaziou a Lixeira (código " + r + ").");
                        }
                        break;
                    case "componentes":
                        return Componentes();
                    case "entrega":
                        return Entrega(a);
                    case "update":
                        {
                            // o Windows Update segura os arquivos enquanto roda
                            var religar = new List<string>();
                            foreach (string s in new[] { "wuauserv", "BITS" })
                                if (Servicos.Rodando(s)) { try { Servicos.Para(s, true); religar.Add(s); } catch { } }
                            try { Locais(a, ref bytes, ref arquivos, pulados); }
                            finally { foreach (string s in religar) { try { Servicos.Inicia(s); } catch { } } }
                        }
                        break;
                    case "discord":
                        {
                            bool estava = Discord.Fecha();
                            try { Locais(a, ref bytes, ref arquivos, pulados); }
                            finally { if (estava) { try { Discord.Abre(); } catch { } } }
                        }
                        break;
                    default:
                        Locais(a, ref bytes, ref arquivos, pulados);
                        break;
                }
            }
            catch (Exception e) { return Resultado.Falha(a.Nome + ": " + Sistema.Explica(e)); }
            Log.Escreve("limpeza", a.Id, arquivos + " arquivos, " + bytes + " bytes" + (pulados.Count > 0 ? ", pulados: " + string.Join(", ", pulados) : ""));
            var res = pulados.Count > 0 && arquivos == 0
                ? Resultado.Falha(a.Nome + ": " + string.Join(", ", pulados) + (pulados.Count == 1 ? " está aberto" : " estão abertos") + ". Feche e limpe de novo.")
                : Resultado.Sucesso(a.Nome + ": " + Resumo(arquivos, bytes) + (pulados.Count > 0 ? " Pulado porque está aberto: " + string.Join(", ", pulados) + "." : ""));
            res.Bytes = bytes;
            return res;
        }

        static string Resumo(int arquivos, long bytes)
        {
            return arquivos == 0 ? "nada para apagar." : U2.Plural(arquivos, "arquivo apagado", "arquivos apagados") + ", " + Tamanho(bytes) + " liberados.";
        }

        static void Locais(AlvoLimpeza a, ref long bytes, ref int arquivos, List<string> pulados)
        {
            var abertos = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (LocalLimpeza lc in a.Locais)
            {
                if (lc.Processo != null)
                {
                    bool aberto;
                    if (!abertos.TryGetValue(lc.Processo, out aberto)) abertos[lc.Processo] = aberto = Aberto(lc.Processo);
                    if (aberto)
                    {
                        if (Directory.Exists(lc.Pasta) && !pulados.Contains(lc.Dono)) pulados.Add(lc.Dono);
                        continue;
                    }
                }
                Percorre(lc, Limite(a), true, ref bytes, ref arquivos);
            }
        }

        // Mesmo que a Limpeza de Disco faz em "Limpeza do Windows Update"
        static Resultado Componentes()
        {
            if (Sistema.Simulado) return Resultado.Sucesso("Versões antigas de atualizações: limpas.");
            int codigo;
            string saida = Sistema.Executa(Path.Combine(Environment.SystemDirectory, "Dism.exe"), "/Online /Cleanup-Image /StartComponentCleanup", out codigo, 45 * 60 * 1000);
            Log.Escreve("limpeza", "componentes", "código " + codigo);
            if (codigo != 0)
                return Resultado.Falha("Versões antigas de atualizações: o DISM terminou com o código " + codigo + "." + (codigo == -2146498554 ? " Tem uma atualização esperando reiniciar: reinicie e tente de novo." : ""));
            return Resultado.Sucesso("Versões antigas de atualizações: limpas pelo Windows.");
        }

        static Resultado Entrega(AlvoLimpeza a)
        {
            long antes = 0; int n = 0;
            foreach (LocalLimpeza lc in a.Locais) Percorre(lc, DateTime.MaxValue, false, ref antes, ref n);
            if (!Sistema.Simulado)
            {
                int codigo;
                Sistema.Executa(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                    "-NoProfile -NonInteractive -Command \"Delete-DeliveryOptimizationCache -Force\"", out codigo, 5 * 60 * 1000);
                if (codigo != 0) return Resultado.Falha("Cache de otimização de entrega: o Windows não limpou (código " + codigo + ").");
            }
            long depois = 0; int m = 0;
            foreach (LocalLimpeza lc in a.Locais) Percorre(lc, DateTime.MaxValue, false, ref depois, ref m);
            long livre = Math.Max(0, antes - depois);
            Log.Escreve("limpeza", "entrega", livre + " bytes");
            var r = Resultado.Sucesso("Cache de otimização de entrega: " + Resumo(Math.Max(0, n - m), livre));
            r.Bytes = livre;
            return r;
        }

        public static string Tamanho(long bytes)
        {
            if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.0") + " GB";
            if (bytes >= 1L << 20) return (bytes / (double)(1L << 20)).ToString("0") + " MB";
            if (bytes >= 1L << 10) return (bytes / (double)(1L << 10)).ToString("0") + " KB";
            return bytes + " bytes";
        }

        // ---- driver da placa de video (para lembrar de limpar os shaders) ----
        public static string VersaoDriver()
        {
            try
            {
                var g = Hardware.Gpus().Where(x => x.Fabricante != "Microsoft").Select(x => x.Nome + " " + x.Driver).ToList();
                return g.Count == 0 ? null : string.Join(" | ", g);
            }
            catch { return null; }
        }

        // ---- hibernacao: apaga o hiberfil.sys (tem desfazer) ----
        public const string IdHibernacao = "hibernacao";

        public static Ajuste AjusteHibernacao()
        {
            var a = new Ajuste();
            a.Id = IdHibernacao; a.Secao = "limpeza"; a.Icone = Icones.Lua;
            a.Titulo = "Desligar a hibernação";
            long tam = Hibernacao.Tamanho();
            a.Descricao = "Apaga o arquivo de hibernação (hiberfil.sys)" + (tam > 0 ? ", que ocupa " + Tamanho(tam) + " no disco." : ", que ocupa uns 40% da memória RAM no disco.") +
                          " A Inicialização Rápida também desliga.";
            a.Nota = Hardware.TemBateria() ? "Neste notebook, a opção Hibernar some do menu de energia. Desfazer traz de volta."
                                           : "Desligar o PC e o modo Suspender continuam iguais. Desfazer traz de volta.";
            a.Efeitos = new[] { "Estabilidade" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => new List<Op> { new OpHibernacao(false) };
            return a;
        }
    }

    // Texto no plural sem depender da parte visual
    static class U2
    {
        public static string Plural(int n, string um, string varios) { return n + " " + (n == 1 ? um : varios); }
    }

    public static class Hibernacao
    {
        static bool? falso;
        public static void Simula(bool? ligada) { falso = ligada; }

        static string Disco { get { return Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)); } }

        // hiberfil.sys fica travado: FindFirstFile acha mesmo assim
        public static long Tamanho()
        {
            if (Sistema.Simulado) return falso == true ? 6L << 30 : 0;
            try
            {
                FileInfo f = new DirectoryInfo(Disco).GetFiles("hiberfil.sys").FirstOrDefault();
                return f == null ? 0 : f.Length;
            }
            catch { return 0; }
        }

        public static bool Ligada()
        {
            if (Sistema.Simulado) return falso ?? true;
            int? v = Registro.LeInt(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled");
            return v == 1 || Tamanho() > 0;
        }

        public static void Define(bool ligada)
        {
            if (Sistema.Simulado) { falso = ligada; return; }
            int codigo;
            string saida = Sistema.Executa(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), ligada ? "/hibernate on" : "/hibernate off", out codigo, 60000);
            if (codigo != 0) throw new InvalidOperationException("o powercfg não " + (ligada ? "ligou" : "desligou") + " a hibernação: " + (saida ?? "").Trim());
        }
    }

    public class OpHibernacao : Op
    {
        public bool Ligada;
        public OpHibernacao(bool ligada) { Ligada = ligada; }

        public override string Tipo { get { return "hibernacao"; } }
        public override string Alvo { get { return "hiberfil"; } }
        public override string Descricao { get { return "hibernação " + (Ligada ? "ligada" : "desligada"); } }

        public override bool NoAlvo() { return Hibernacao.Ligada() == Ligada; }

        public override Original Captura()
        {
            Original o = Novo();
            o.Existia = true;
            o.Valor = Hibernacao.Ligada() ? "1" : "0";
            return o;
        }

        public override void Aplica(Original original) { Hibernacao.Define(Ligada); }

        public static void Restaura(Original o) { Hibernacao.Define(o.Valor == "1"); }
    }
}
