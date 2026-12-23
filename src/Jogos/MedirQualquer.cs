using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Sato_fps
{
    public class EstadoMedicao
    {
        public int Pid { get; set; }            // processo do Sato_fps que esta medindo
        public string Estado { get; set; }      // esperando, medindo
        public string Jogo { get; set; }
        public string Inicio { get; set; }
    }

    // "Medir o proximo jogo": um Sato_fps escondido espera um jogo aparecer na frente,
    // mede ate ele fechar e guarda na planilha. Serve para qualquer jogo DirectX 9 a 12.
    public static class MedirQualquer
    {
        static string ArquivoEstado { get { return Dados.Arquivo("medindo.json"); } }
        static string ArquivoParar { get { return Dados.Arquivo("parar-medicao"); } }

        // Medicao em andamento (null se nao ha nenhuma)
        public static EstadoMedicao Atual()
        {
            if (Dados.Pasta == null || !File.Exists(ArquivoEstado)) return null;
            EstadoMedicao e = null;
            try { e = Dados.LeJson<EstadoMedicao>("medindo.json"); } catch { }
            if (e == null || !Vivo(e.Pid))
            {
                try { File.Delete(ArquivoEstado); } catch { }
                return null;
            }
            return e;
        }

        static bool Vivo(int pid)
        {
            try { using (Process p = Process.GetProcessById(pid)) return !p.HasExited && p.ProcessName.Equals("Sato_fps", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        public static Resultado Comeca()
        {
            if (!Sistema.EhAdmin) return Resultado.Falha("Abra o Sato_fps como administrador para medir o FPS.");
            if (Atual() != null) return Resultado.Falha("Já tem uma medição esperando um jogo.");
            try { File.Delete(ArquivoParar); } catch { }
            var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--medir-fps");
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            Process.Start(psi).Dispose();
            for (int i = 0; i < 20 && Atual() == null; i++) Thread.Sleep(250);    // espera ligar o medidor
            return Atual() != null ? Resultado.Sucesso("Pode abrir o jogo.") : Resultado.Falha("O medidor não ligou. Veja o acoes.log.");
        }

        public static void Para()
        {
            try { File.WriteAllText(ArquivoParar, DateTime.Now.ToString("o")); } catch { }
        }

        static bool PediuParar() { return File.Exists(ArquivoParar); }

        static void Grava(EstadoMedicao e) { Dados.GravaJson("medindo.json", e); }

        // Roda no processo escondido (Sato_fps.exe --medir-fps)
        public static void Roda()
        {
            var est = new EstadoMedicao();
            est.Pid = Process.GetCurrentProcess().Id;
            est.Estado = "esperando";
            est.Inicio = DateTime.Now.ToString("o");
            string nota = Config.Atual.Nota;
            MedidorFps m = null;
            Gravador gravador = null;
            try
            {
                m = new MedidorFps();
                Grava(est);
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.Normal; } catch { }

                // 1) espera um jogo: em primeiro plano, 30+ quadros por segundo durante 10 s
                int alvo = 0, candidato = 0, seguidos = 0;
                var limite = DateTime.Now.AddMinutes(20);
                while (alvo == 0)
                {
                    if (PediuParar() || DateTime.Now > limite) { Log.Escreve("fps", "medir", "nenhum jogo apareceu"); return; }
                    Thread.Sleep(1000);
                    Dictionary<int, int> c = m.Contagem();
                    int frente = MedidorFps.PidEmPrimeiroPlano(), q;
                    c.TryGetValue(frente, out q);
                    if (MedidorFps.PareceJogo(frente, q))
                    {
                        if (frente == candidato) seguidos++; else { candidato = frente; seguidos = 1; }
                        if (seguidos >= 10) alvo = candidato;
                    }
                    else { candidato = 0; seguidos = 0; }
                }

                // 2) mede ate o jogo fechar (ou pedirem para parar)
                est.Estado = "medindo";
                est.Jogo = MedidorFps.NomeDoJogo(alvo);
                Grava(est);
                m.MudaAlvo(alvo);
                gravador = new Gravador(alvo);
                var usos = new List<int>();
                bool amd = Hardware.FabricanteGpu() == "AMD" && GpuAmd.Abre();
                int passo = 0;
                using (Process jogo = Process.GetProcessById(alvo))
                {
                    while (!Fechou(jogo) && !PediuParar())
                    {
                        m.Contando = MedidorFps.PidEmPrimeiroPlano() == alvo;
                        m.Contagem();
                        if (passo % 5 == 0) { int u = amd ? GpuAmd.Uso() : ModoJogo.UsoGpuDe(alvo); if (u >= 0) usos.Add(u); }
                        passo++;
                        Thread.Sleep(1000);
                    }
                }
                m.Dispose();
                gravador.Para();
                ResultadoFps r = m.Resultado();
                int? mediana = null;
                if (usos.Count > 0) { usos.Sort(); mediana = usos[usos.Count / 2]; }
                if (r != null && r.Segundos >= 30) Medicao.Grava(est.Jogo, nota, "", new[] { Medicao.De(r) }, mediana);
                Log.Escreve("fps", "medir", est.Jogo + ": " + (r == null ? "poucos quadros" : r.Quadros + " quadros, " + (int)r.Segundos + " s, média " + (int)r.Media + ", 1% low " + (int)r.Low1 + ", " + r.Perdidos + " eventos perdidos"));
                gravador.Termina(m.Trechos(), r, est.Jogo, nota, "");
            }
            catch (Exception e) { Log.Escreve("fps", "medir", Sistema.Explica(e)); }
            finally
            {
                if (m != null) m.Dispose();
                if (gravador != null) gravador.Dispose();
                try { File.Delete(ArquivoEstado); } catch { }
                try { File.Delete(ArquivoParar); } catch { }
            }

            bool janelaFechada;
            using (var mx = new Mutex(false, Sistema.NomeMutex, out janelaFechada)) { }
            if (janelaFechada && est.Estado == "medindo")
            {
                var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--pagina fps");
                psi.UseShellExecute = false;
                try { Process.Start(psi); } catch { }
            }
        }

        static bool Fechou(Process p)
        {
            try { return p.HasExited; }
            catch { return !Vivo2(p.Id); }      // sem permissao para perguntar: confere pela lista
        }

        static bool Vivo2(int pid)
        {
            try { using (Process.GetProcessById(pid)) return true; } catch { return false; }
        }
    }
}
