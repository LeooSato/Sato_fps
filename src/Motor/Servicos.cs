using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace Sato_fps
{
    public class InfoServico
    {
        public string Nome, Exibicao, Inicio, Caminho;
        public bool Rodando;
    }

    // Servicos do Windows. O tipo de inicio muda pelo proprio Gerenciador de Servicos
    // (ChangeServiceConfig), que vale na hora; gravar direto no registro so valeria no boot.
    public static class Servicos
    {
        // ---- simulacao (testes) ----
        static Dictionary<string, InfoServico> falsos = new Dictionary<string, InfoServico>(StringComparer.OrdinalIgnoreCase);

        public static void Simula(string nome, string inicio, bool rodando, string exibicao, string caminho)
        {
            var s = new InfoServico();
            s.Nome = nome; s.Inicio = inicio; s.Rodando = rodando; s.Exibicao = exibicao ?? nome; s.Caminho = caminho;
            falsos[nome] = s;
        }

        public static void LimpaSimulacao() { falsos.Clear(); }

        static InfoServico Falso(string nome)
        {
            InfoServico s;
            return falsos.TryGetValue(nome, out s) ? s : null;
        }

        // ---- leitura ----
        public static bool Existe(string nome)
        {
            if (Sistema.Simulado) return Falso(nome) != null;
            return Registro.ChaveExiste(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Services\" + nome) && Inicio(nome) != null;
        }

        public static string Inicio(string nome)
        {
            if (Sistema.Simulado) { var f = Falso(nome); return f == null ? null : f.Inicio; }
            try
            {
                using (var sc = new ServiceController(nome))
                {
                    ServiceStartMode modo = sc.StartType;
                    if (modo == ServiceStartMode.Automatic)
                    {
                        int? atrasado = Registro.LeInt(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Services\" + nome, "DelayedAutostart");
                        return atrasado == 1 ? "AutomaticDelayed" : "Automatic";
                    }
                    return modo.ToString();
                }
            }
            catch (InvalidOperationException) { return null; }
        }

        public static bool Rodando(string nome)
        {
            if (Sistema.Simulado) { var f = Falso(nome); return f != null && f.Rodando; }
            try
            {
                using (var sc = new ServiceController(nome))
                    return sc.Status != ServiceControllerStatus.Stopped;
            }
            catch (InvalidOperationException) { return false; }
        }

        public static List<InfoServico> Lista()
        {
            if (Sistema.Simulado) return falsos.Values.ToList();
            var lista = new List<InfoServico>();
            foreach (ServiceController sc in ServiceController.GetServices())
            {
                using (sc)
                {
                    try
                    {
                        var s = new InfoServico();
                        s.Nome = sc.ServiceName;
                        s.Exibicao = sc.DisplayName;
                        s.Rodando = sc.Status != ServiceControllerStatus.Stopped;
                        s.Inicio = sc.StartType.ToString();
                        s.Caminho = CaminhoExe(Registro.LeTexto(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Services\" + s.Nome, "ImagePath"));
                        lista.Add(s);
                    }
                    catch (InvalidOperationException) { }
                }
            }
            return lista;
        }

        // "C:\x\y.exe" -k algo  ->  C:\x\y.exe
        public static string CaminhoExe(string comando)
        {
            if (string.IsNullOrWhiteSpace(comando)) return null;
            string c = Environment.ExpandEnvironmentVariables(comando.Trim());
            if (c.StartsWith("\"")) { int fim = c.IndexOf('"', 1); return fim > 1 ? c.Substring(1, fim - 1) : c.Trim('"'); }
            if (c.StartsWith(@"\??\")) c = c.Substring(4);
            if (c.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase))
                c = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + c.Substring(11);
            else if (c.StartsWith(@"System32\", StringComparison.OrdinalIgnoreCase))
                c = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), c);
            int exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe > 0) return c.Substring(0, exe + 4);
            int sys = c.IndexOf(".sys", StringComparison.OrdinalIgnoreCase);
            if (sys > 0) return c.Substring(0, sys + 4);
            int espaco = c.IndexOf(' ');
            return espaco > 0 ? c.Substring(0, espaco) : c;
        }

        // ---- mudancas ----
        const uint SC_MANAGER_CONNECT = 0x0001, SERVICE_QUERY_CONFIG = 0x0001, SERVICE_CHANGE_CONFIG = 0x0002;
        const uint SERVICE_NO_CHANGE = 0xFFFFFFFF, SERVICE_CONFIG_DELAYED_AUTO_START_INFO = 3;

        [StructLayout(LayoutKind.Sequential)]
        struct AtrasoInfo { public int Atrasado; }

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr OpenSCManager(string maquina, string banco, uint acesso);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr OpenService(IntPtr scm, string nome, uint acesso);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool ChangeServiceConfig(IntPtr servico, uint tipo, uint inicio, uint controleErro, string binario,
            string grupo, IntPtr tag, string dependencias, string conta, string senha, string exibicao);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool ChangeServiceConfig2(IntPtr servico, uint nivel, ref AtrasoInfo info);
        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool CloseServiceHandle(IntPtr h);

        public static void DefineInicio(string nome, string inicio)
        {
            if (Sistema.Simulado)
            {
                var f = Falso(nome);
                if (f == null) throw new InvalidOperationException("serviço não existe: " + nome);
                f.Inicio = inicio; return;
            }
            uint codigo;
            switch (inicio)
            {
                case "Boot": codigo = 0; break;
                case "System": codigo = 1; break;
                case "Automatic": case "AutomaticDelayed": codigo = 2; break;
                case "Manual": codigo = 3; break;
                case "Disabled": codigo = 4; break;
                default: throw new ArgumentException("tipo de início desconhecido: " + inicio);
            }
            IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
            if (scm == IntPtr.Zero) throw new Win32Exception();
            try
            {
                IntPtr s = OpenService(scm, nome, SERVICE_QUERY_CONFIG | SERVICE_CHANGE_CONFIG);
                if (s == IntPtr.Zero) throw new Win32Exception();
                try
                {
                    if (!ChangeServiceConfig(s, SERVICE_NO_CHANGE, codigo, SERVICE_NO_CHANGE, null, null, IntPtr.Zero, null, null, null, null))
                        throw new Win32Exception();
                    if (codigo == 2)
                    {
                        var info = new AtrasoInfo();
                        info.Atrasado = inicio == "AutomaticDelayed" ? 1 : 0;
                        ChangeServiceConfig2(s, SERVICE_CONFIG_DELAYED_AUTO_START_INFO, ref info);
                    }
                }
                finally { CloseServiceHandle(s); }
            }
            finally { CloseServiceHandle(scm); }
        }

        public static void Para(string nome, bool esperar)
        {
            if (Sistema.Simulado) { var f = Falso(nome); if (f != null) f.Rodando = false; return; }
            using (var sc = new ServiceController(nome))
            {
                if (sc.Status == ServiceControllerStatus.Stopped || sc.Status == ServiceControllerStatus.StopPending) return;
                sc.Stop();
                if (esperar) sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
            }
        }

        public static void Inicia(string nome)
        {
            if (Sistema.Simulado) { var f = Falso(nome); if (f != null) f.Rodando = true; return; }
            using (var sc = new ServiceController(nome))
            {
                if (sc.Status == ServiceControllerStatus.Running || sc.Status == ServiceControllerStatus.StartPending) return;
                sc.Start();
            }
        }
    }
}
