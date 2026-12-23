using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Sato_fps
{
    public class Medida
    {
        public int Segundos, Media, Low;
    }

    public class LinhaMedicao
    {
        public string Data, Nota, Oc, Segundos, FpsMedio, Fps1Low, UsoGpu, Jogo;
    }

    // O CS2 escreve no console, ao sair de um mapa:
    //   [VProf] Summary of 54846 frames ...
    //   [VProf] FPS: Avg=187.5, P1=104.7
    // Com -con_logfile, isso vai para um arquivo em game\csgo.
    public static class Medicao
    {
        static readonly Regex Resumo = new Regex(@"Summary of (\d+) frames");
        static readonly Regex Fps = new Regex(@"FPS: Avg=([\d.]+), P1=([\d.]+)");

        public static List<Medida> LeLog(string arquivo)
        {
            var lista = new List<Medida>();
            if (arquivo == null || !File.Exists(arquivo)) return lista;
            string[] linhas;
            using (var fs = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs))
                linhas = sr.ReadToEnd().Split('\n');
            int quadros = 0;
            foreach (string linha in linhas)
            {
                Match m = Resumo.Match(linha);
                if (m.Success) { quadros = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); continue; }
                m = Fps.Match(linha);
                if (!m.Success) continue;
                double media = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                double low = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                int segundos = media > 0 ? (int)(quadros / media) : 0;
                quadros = 0;
                if (segundos >= 30)          // menos que isso e so o carregamento do mapa
                {
                    var md = new Medida();
                    md.Segundos = segundos; md.Media = (int)media; md.Low = (int)low;
                    lista.Add(md);
                }
            }
            return lista;
        }

        public static string Csv { get { return Dados.Arquivo("medicoes-fps.csv"); } }
        const string Cabecalho = "Data;Nota;OC;Segundos;FpsMedio;Fps1Low;UsoGPU;Jogo";

        static string Campo(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"").Replace(";", ",") + "\""; }

        public static Medida De(ResultadoFps r)
        {
            var m = new Medida();
            m.Segundos = (int)r.Segundos; m.Media = (int)Math.Round(r.Media); m.Low = (int)Math.Round(r.Low1);
            return m;
        }

        public static void Grava(string nota, string oc, IEnumerable<Medida> medidas, int? usoGpu) { Grava("CS2", nota, oc, medidas, usoGpu); }

        public static void Grava(string jogo, string nota, string oc, IEnumerable<Medida> medidas, int? usoGpu)
        {
            var sb = new StringBuilder();
            if (!File.Exists(Csv)) sb.AppendLine(Cabecalho);
            else AtualizaCabecalho();
            string data = DateTime.Now.ToString("dd/MM/yyyy HH:mm");
            foreach (Medida m in medidas)
                sb.AppendLine(string.Join(";", Campo(data), Campo(nota), Campo(oc), Campo(m.Segundos.ToString()),
                    Campo(m.Media.ToString()), Campo(m.Low.ToString()), Campo(usoGpu.HasValue ? usoGpu.Value.ToString() : ""), Campo(jogo)));
            File.AppendAllText(Csv, sb.ToString(), new UTF8Encoding(true));
        }

        // Planilhas da versao anterior nao tinham a coluna Jogo (eram todas do CS2)
        static void AtualizaCabecalho()
        {
            try
            {
                string[] linhas = File.ReadAllLines(Csv, Encoding.UTF8);
                if (linhas.Length == 0 || linhas[0].Contains(";Jogo")) return;
                linhas[0] = Cabecalho;
                File.WriteAllLines(Csv, linhas, new UTF8Encoding(true));
            }
            catch { }
        }

        public static List<LinhaMedicao> Historico(int ultimas) { return Historico(ultimas, null); }

        // jogo: "CS2", "Valorant"... ou null para todos
        public static List<LinhaMedicao> Historico(int ultimas, string jogo)
        {
            var lista = new List<LinhaMedicao>();
            if (Dados.Pasta == null || !File.Exists(Csv)) return lista;
            foreach (string linha in File.ReadAllLines(Csv, Encoding.UTF8).Skip(1))
            {
                string[] c = linha.Split(';').Select(x => x.Trim().Trim('"')).ToArray();
                if (c.Length < 7) continue;
                var l = new LinhaMedicao();
                l.Data = c[0]; l.Nota = c[1]; l.Oc = c[2]; l.Segundos = c[3]; l.FpsMedio = c[4]; l.Fps1Low = c[5]; l.UsoGpu = c[6];
                l.Jogo = c.Length > 7 && c[7].Length > 0 ? c[7] : "CS2";
                if (jogo != null && !string.Equals(l.Jogo, jogo, StringComparison.OrdinalIgnoreCase)) continue;
                lista.Add(l);
            }
            return lista.Skip(Math.Max(0, lista.Count - ultimas)).Reverse().ToList();
        }

        public static string Dica(int? usoGpu, bool caiu)
        {
            if (!usoGpu.HasValue) return null;
            if (usoGpu.Value >= 95) return "A placa de vídeo ficou no limite: " + (caiu ? "menos qualidade gráfica (MSAA) deve" : "overclock da GPU ou menos qualidade gráfica (MSAA) devem") + " ajudar.";
            return "Sobrou placa de vídeo: quem segura o FPS é o processador ou um limite de FPS, e overclock da GPU quase não muda nada.";
        }
    }
}
