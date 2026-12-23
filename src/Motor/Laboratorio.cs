using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;

namespace Sato_fps
{
    // Uma medicao de 60 segundos
    public class MedidaLab
    {
        public double Media { get; set; }
        public double Low1 { get; set; }
        public double Pior1 { get; set; }
        public int Engasgos { get; set; }
        public double Engasgo { get; set; }          // % do tempo
        public double Segundos { get; set; }
        public string Quando { get; set; }

        [ScriptIgnore] public double EngasgosPorMinuto { get { return Segundos > 0 ? Engasgos * 60.0 / Segundos : Engasgos; } }

        public static MedidaLab De(ResultadoFps r)
        {
            var m = new MedidaLab();
            m.Media = r.Media; m.Low1 = r.Low1; m.Pior1 = r.Pior1; m.Engasgos = r.Engasgos; m.Engasgo = r.Engasgo; m.Segundos = r.Segundos;
            m.Quando = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
            return m;
        }

        public bool Vale() { return Media > 0 && Media < 100000 && Low1 > 0 && Low1 < 100000 && Pior1 > 0 && Pior1 < 100000 && Engasgos >= 0; }
    }

    // Um teste de antes e depois. Vai para o arquivo a cada passo, entao continua depois de reiniciar o PC.
    public class Experimento
    {
        public string Id { get; set; }
        public string Ajuste { get; set; }           // id do catalogo ou "modo-hard"
        public string Titulo { get; set; }
        public bool PedeReinicio { get; set; }
        public bool Inverso { get; set; }            // o ajuste ja estava ativo: mede com ele, desfaz e mede sem
        public int PorLado { get; set; }             // medicoes de cada lado, de 3 a 5
        public string Processo { get; set; }         // o jogo da primeira medicao vale para o teste inteiro
        public string Jogo { get; set; }
        public string Passo { get; set; }            // antes, mudar, depois, fim
        public List<MedidaLab> Antes { get; set; }
        public List<MedidaLab> Depois { get; set; }
        public string Criado { get; set; }
        public string Mudou { get; set; }            // quando o ajuste foi aplicado (ou desfeito)
        public string Terminou { get; set; }
        public bool Visto { get; set; }              // a pessoa ja saiu da tela do resultado

        public Experimento() { Antes = new List<MedidaLab>(); Depois = new List<MedidaLab>(); PorLado = 3; }

        [ScriptIgnore] public bool EhHard { get { return Ajuste == Laboratorio.IdHard; } }
        [ScriptIgnore] public bool Medindo { get { return Passo == "antes" || Passo == "depois"; } }
        [ScriptIgnore] public List<MedidaLab> LadoAgora { get { return Passo == "antes" ? Antes : Depois; } }
        // neste passo o ajuste tem que estar ligado?
        [ScriptIgnore] public bool ComAjuste { get { return (Passo == "antes") == Inverso; } }
        [ScriptIgnore] public List<MedidaLab> Sem { get { return Inverso ? Depois : Antes; } }
        [ScriptIgnore] public List<MedidaLab> Com { get { return Inverso ? Antes : Depois; } }

        // Aplicou um ajuste que so vale depois de reiniciar, e o PC ainda nao reiniciou
        public bool FaltaReiniciar(DateTime boot)
        {
            DateTime t;
            return Passo == "depois" && PedeReinicio && DateTime.TryParse(Mudou, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) && t > boot;
        }
    }

    public class ArquivoLab
    {
        public int Versao { get; set; }
        public Experimento Atual { get; set; }
        public List<Experimento> Historico { get; set; }      // do mais novo para o mais antigo
        public ArquivoLab() { Versao = 1; Historico = new List<Experimento>(); }
    }

    // O que o processo escondido esta fazendo
    public class EstadoLab
    {
        public int Pid { get; set; }
        public string Estado { get; set; }          // esperando, medindo, pausado
        public double Contados { get; set; }        // segundos medidos ate "Desde"
        public string Desde { get; set; }
        public string Aviso { get; set; }           // por que recusou ou parou a ultima medicao
    }

    public enum Veredito { Faltam, Inconclusivo, Igual, Melhorou, Piorou }

    // Um numero (FPS medio, 1% low...) comparado entre os dois lados
    public class Comparacao
    {
        public double Sem, Com;         // medianas
        public double Dif;              // 0,03 = subiu 3% com o ajuste
        public double Normal;           // a diferenca que este PC mostra sozinho, sem mudar nada
        public int Sinal;               // 1 subiu, -1 caiu, 0 nao da para afirmar
        public bool Parecido;           // da para descartar uma diferenca que importa
        public double NoMaximo;         // ate onde a diferenca pode chegar
        public bool JaVinha;            // o numero ja vinha subindo (ou caindo) antes da mudanca
    }

    public class Analise
    {
        public Veredito Veredito = Veredito.Faltam;
        public string Motivo;           // poucas, media, low, misto, tendencia, variacao, igual
        public Comparacao Media, Low, Pior, Engasgos;
    }

    // "Funciona mesmo?": mede o jogo antes e depois de um ajuste e compara com criterio.
    public static class Laboratorio
    {
        public const string IdHard = "modo-hard";
        public const int Minimo = 3, Maximo = 5, SegundosMedicao = 60, MinutosParado = 40, SegundosJogoAberto = 120;
        const string Nome = "laboratorio.json", NomeEstado = "laboratorio-medindo.json";

        // ================= veredito =================
        // O problema: sao so 3 a 5 medicoes de cada lado, e o FPS muda sozinho de uma para outra.
        // Tudo e comparado em porcentagem (logaritmo). A "variacao normal" soma duas coisas:
        //   1) o vai e vem entre as medicoes do mesmo lado, com a margem de 95% da distribuicao t (com
        //      poucas medicoes ela e bem maior). Tres medicoes iguais por sorte nao zeram a conta: ha um
        //      piso, que vale como 4 medicoes a mais com a variacao de uma cena repetida com cuidado;
        //   2) o que muda ao reabrir o jogo ou reiniciar o PC, que nenhuma medicao do mesmo lado mostra.
        // Melhorou ou piorou: a diferenca das medianas passa dessa variacao E do minimo (2% na media,
        // 4% no 1% low), e mais da metade das medicoes de um lado fica fora da faixa do outro lado.
        // Os numeros foram ajustados em simulacao: sem diferenca nenhuma, "Melhorou" ou "Piorou" sai em
        // menos de 5% dos casos com ruido de jogo (ver testes/TestesLaboratorio.cs).
        const double MinMedia = 0.02, MinLow = 0.04;
        const double ImportaMedia = 0.05, ImportaLow = 0.10;        // "Igual" = da para descartar mais do que isto
        const double PisoMedia = 0.01, PisoLow = 0.02, PesoPiso = 4;
        const double ReabrirMedia = 0.0085, ReabrirLow = 0.017;
        static readonly double[] T95 = { 0, 12.71, 4.30, 3.18, 2.78, 2.57, 2.45, 2.36, 2.31, 2.26, 2.23, 2.20, 2.18 };

        // sem e com na ordem em que foram medidos. Quem foi medido primeiro nao muda o resultado, fora a
        // checagem de tendencia, que precisa saber para que lado o tempo corre.
        public static Analise Julga(IList<MedidaLab> sem, IList<MedidaLab> com, bool comPrimeiro)
        {
            var a = new Analise();
            if (sem.Count < Minimo || com.Count < Minimo) { a.Motivo = "poucas"; return a; }
            Func<MedidaLab, double> raiz = m => Math.Sqrt(m.EngasgosPorMinuto);
            a.Media = Compara(sem, com, m => Math.Log(m.Media), PisoMedia, ReabrirMedia, MinMedia, ImportaMedia, comPrimeiro);
            // Quem decide e o Low1 (percentil 99): em 60 s ele se repete bem melhor que o Pior1, que e a media do
            // 1% mais lento e muda muito com uma travada so. Por isso o Pior1 nao da vitoria: ele so tira.
            a.Low = Compara(sem, com, m => Math.Log(m.Low1), PisoLow, ReabrirLow, MinLow, ImportaLow, comPrimeiro);
            a.Pior = Compara(sem, com, m => Math.Log(m.Pior1), PisoLow, ReabrirLow, 2 * MinLow, ImportaLow, comPrimeiro);
            // contagem: a raiz deixa a variacao parecida com 2 ou com 200 travadinhas (0,5 e a do puro acaso)
            a.Engasgos = Compara(sem, com, raiz, 0.5, 0.3, 0.7, 0, comPrimeiro);
            a.Engasgos.Sem = Mediana(sem.Select(m => m.EngasgosPorMinuto)); a.Engasgos.Com = Mediana(com.Select(m => m.EngasgosPorMinuto));
            bool maisEngasgos = a.Engasgos.Sinal > 0;
            // basta parecer que travou mais para nao dar vitoria
            bool talvezMais = maisEngasgos || a.Pior.Sinal < 0 ||
                              (a.Engasgos.Com - a.Engasgos.Sem >= 3 && Math.Sqrt(a.Engasgos.Com) - Math.Sqrt(a.Engasgos.Sem) >= 1);

            int v = a.Media.Sinal != 0 ? a.Media.Sinal : a.Low.Sinal;
            a.Veredito = Veredito.Inconclusivo;
            if (v != 0)
            {
                // media e 1% low em sentidos opostos, ou travou mais: um ganhou e o outro perdeu
                bool contra = a.Media.Sinal * a.Low.Sinal < 0 || v * a.Media.Dif < -MinMedia / 2 || v * a.Low.Dif < -MinLow;
                if (contra || (v > 0 && talvezMais)) { a.Motivo = "misto"; return a; }
                a.Veredito = v > 0 ? Veredito.Melhorou : Veredito.Piorou;
                a.Motivo = a.Media.Sinal != 0 ? "media" : "low";
                return a;
            }
            if (a.Media.JaVinha || a.Low.JaVinha) a.Motivo = "tendencia";
            else if (maisEngasgos || a.Pior.Sinal < 0) a.Motivo = "misto";
            else if (a.Media.Parecido && a.Low.Parecido) { a.Veredito = Veredito.Igual; a.Motivo = "igual"; }
            else a.Motivo = "variacao";
            return a;
        }

        public static Analise Julga(Experimento e) { return Julga(e.Sem, e.Com, e.Inverso); }

        static Comparacao Compara(IList<MedidaLab> sem, IList<MedidaLab> com, Func<MedidaLab, double> valor,
                                  double piso, double reabrir, double minimo, double importa, bool comPrimeiro)
        {
            double[] a = sem.Select(valor).ToArray(), b = com.Select(valor).ToArray();
            double ma = Mediana(a), mb = Mediana(b), d = mb - ma, soma = Desvios(a) + Desvios(b);
            int gl = a.Length + b.Length - 2;
            // vale a maior das duas margens: so com as medicoes, ou com o piso junto
            double margem = Math.Max(T95[gl] * Math.Sqrt(soma / gl),
                                     T95[Math.Min(T95.Length - 1, gl + (int)PesoPiso)] * Math.Sqrt((soma + PesoPiso * piso * piso) / (gl + PesoPiso)));
            margem *= 1.2 * Math.Sqrt(1.0 / a.Length + 1.0 / b.Length);     // 1,2: a mediana de poucas varia mais que a media
            double normal = Math.Sqrt(margem * margem + 8 * reabrir * reabrir);     // 2 desvios da diferenca entre duas sessoes

            var c = new Comparacao();
            c.Sem = Math.Exp(ma); c.Com = Math.Exp(mb); c.Dif = Math.Exp(d) - 1; c.Normal = Math.Exp(normal) - 1;
            c.Parecido = Math.Abs(d) + 0.8 * normal <= importa;     // 0,8: margem de 90%, a de costume para dizer que e igual
            c.NoMaximo = Math.Exp(Math.Abs(d) + 0.8 * normal) - 1;
            int sinal = Math.Sign(d);
            if (Math.Abs(d) <= Math.Max(minimo, normal)) return c;
            c.Parecido = false;
            if (!Repete(a, b, sinal)) return c;
            if (Tendencia(comPrimeiro ? b : a, comPrimeiro ? a : b, comPrimeiro ? -d : d)) { c.JaVinha = true; return c; }
            c.Sinal = sinal;
            return c;
        }

        // Mais da metade das medicoes de cada lado fica fora da faixa do outro lado
        static bool Repete(double[] a, double[] b, int sinal)
        {
            double topoA = a.Max(x => sinal * x), baseB = b.Min(x => sinal * x);
            return b.Count(x => sinal * x > topoA) * 2 > b.Length && a.Count(x => sinal * x < baseB) * 2 > a.Length;
        }

        // Placa esquentando, mapa mudando: se o numero ja vinha andando para o mesmo lado dentro de cada
        // grupo, e isso explica mais da metade da diferenca, o ajuste nao leva o credito.
        static bool Tendencia(double[] primeiro, double[] segundo, double diferenca)
        {
            double passo = (Inclinacao(primeiro) + Inclinacao(segundo)) / 2, distancia = (primeiro.Length + segundo.Length) / 2.0;
            return passo * diferenca > 0 && Math.Abs(passo) * distancia > 0.5 * Math.Abs(diferenca);
        }

        static double Inclinacao(double[] x)
        {
            double meio = (x.Length - 1) / 2.0, media = x.Average(), cima = 0, baixo = 0;
            for (int i = 0; i < x.Length; i++) { cima += (i - meio) * (x[i] - media); baixo += (i - meio) * (i - meio); }
            return cima / baixo;
        }

        static double Desvios(double[] x) { double m = x.Average(); return x.Sum(v => (v - m) * (v - m)); }

        public static double Mediana(IEnumerable<double> x)
        {
            double[] v = x.OrderBy(n => n).ToArray();
            return v.Length == 0 ? 0 : v.Length % 2 == 1 ? v[v.Length / 2] : (v[v.Length / 2 - 1] + v[v.Length / 2]) / 2;
        }

        // ---- textos do veredito ----
        static readonly CultureInfo Br = new CultureInfo("pt-BR");
        public static string Porcento(double fracao) { double p = Math.Abs(fracao * 100); return p.ToString(p < 9.95 ? "0.0" : "0", Br) + "%"; }
        public static string ComSinal(double fracao) { return (Math.Abs(fracao) < 0.0005 ? "" : fracao > 0 ? "+" : "-") + Porcento(fracao); }

        public static string NomeVeredito(Analise a)
        {
            switch (a.Veredito)
            {
                case Veredito.Melhorou: return "Melhorou";
                case Veredito.Piorou: return "Piorou";
                case Veredito.Igual: return "Igual";
                case Veredito.Faltam: return "Faltam medições";
                default: return a.Motivo == "misto" ? "Misto" : "Inconclusivo";
            }
        }

        // Curto, para o selo do cartao e o historico
        public static string Resumo(Analise a)
        {
            string n = NomeVeredito(a);
            if (a.Veredito != Veredito.Melhorou && a.Veredito != Veredito.Piorou) return n.ToLower();
            return a.Motivo == "media" ? n.ToLower() + " " + Porcento(a.Media.Dif) : n.ToLower() + " " + Porcento(a.Low.Dif) + " no 1% low";
        }

        public static string Explica(Analise a)
        {
            switch (a.Motivo)
            {
                case "poucas": return "Precisa de pelo menos " + Minimo + " medições de cada lado.";
                case "media":
                case "low":
                    bool media = a.Motivo == "media";
                    Comparacao c = media ? a.Media : a.Low;
                    return (media ? "O FPS médio " : "O 1% low ") + (c.Sinal > 0 ? "subiu " : "caiu ") + Porcento(c.Dif) + " com o ajuste. Sozinho, sem mudar nada, este número pode variar até " + Porcento(c.Normal) +
                           " aqui, então a diferença passou do que o acaso costuma dar" + (media && a.Low.Sinal == 0 ? ". No 1% low não deu para confirmar diferença." : media ? ", e o 1% low foi junto." : ". No FPS médio não deu para confirmar diferença.");
                case "igual":
                    return "Não apareceu diferença que importe. Se ela existir, é menor que " + Porcento(a.Media.NoMaximo) + " no FPS médio e " + Porcento(a.Low.NoMaximo) + " no 1% low.";
                case "misto":
                    return a.Media.Sinal > 0 || a.Low.Sinal > 0
                        ? "Um número subiu, mas o jogo travou mais ou o outro número caiu. Isso não conta como melhora."
                        : a.Media.Sinal < 0 || a.Low.Sinal < 0 ? "Um número caiu e o outro subiu. Não dá para dizer que piorou nem que melhorou."
                        : "O FPS não mudou de forma clara, mas o jogo travou mais com o ajuste.";
                case "tendencia":
                    return "Os números já vinham mudando sozinhos dentro de cada lado, na mesma direção (placa esquentando ou cena diferente, por exemplo). Não dá para dar o crédito ao ajuste.";
                default:
                    return "As medições variaram demais: aqui, o FPS médio muda até " + Porcento(a.Media.Normal) + " e o 1% low até " + Porcento(a.Low.Normal) + " sem mexer em nada. Um efeito menor que isso não aparece. Tente de novo com 5 medições e uma cena mais repetível.";
            }
        }

        // ================= arquivo =================
        // A janela e o processo escondido mexem no mesmo arquivo: um de cada vez.
        public static ArquivoLab Exemplo;           // so nas capturas de tela: nada e lido nem gravado
        public static EstadoLab ExemploEstado;

        static T Tranca<T>(Func<T> faz)
        {
            Mutex m = null; bool tem = false;
            try
            {
                try { m = new Mutex(false, "Local\\Sato_fps_laboratorio"); tem = m.WaitOne(5000); }
                catch (AbandonedMutexException) { tem = true; }
                catch (UnauthorizedAccessException) { }     // janela sem administrador: so le
                return faz();
            }
            finally { if (m != null) { if (tem) m.ReleaseMutex(); m.Dispose(); } }
        }

        public static ArquivoLab Le() { return Exemplo ?? Tranca(() => LeSemTrava()); }

        static ArquivoLab LeSemTrava()
        {
            if (Dados.Pasta == null || !File.Exists(Dados.Arquivo(Nome))) return new ArquivoLab();
            ArquivoLab a = Dados.LeJson<ArquivoLab>(Nome);
            if (a == null)
            {
                // estragado: o LeJson ja guardou uma copia. Comeca do zero, para nao copiar de novo a cada leitura
                a = new ArquivoLab();
                try { Dados.GravaJson(Nome, a); } catch { }
            }
            if (a.Historico == null) a.Historico = new List<Experimento>();
            a.Historico.RemoveAll(e => !Arruma(e));
            if (!Arruma(a.Atual) || a.Atual.Passo == "fim") a.Atual = null;
            return a;
        }

        static bool Arruma(Experimento e)
        {
            if (e == null || string.IsNullOrEmpty(e.Ajuste) || !new[] { "antes", "mudar", "depois", "fim" }.Contains(e.Passo)) return false;
            if (e.Antes == null) e.Antes = new List<MedidaLab>();
            if (e.Depois == null) e.Depois = new List<MedidaLab>();
            e.Antes.RemoveAll(m => m == null || !m.Vale()); e.Depois.RemoveAll(m => m == null || !m.Vale());
            e.PorLado = Math.Max(Minimo, Math.Min(Maximo, e.PorLado));
            if (e.Titulo == null) e.Titulo = e.Ajuste;
            if (e.Id == null) e.Id = e.Criado ?? e.Ajuste;
            return true;
        }

        static ArquivoLab Muda(Action<ArquivoLab> mexe)
        {
            if (Exemplo != null) return Exemplo;
            return Tranca(() => { ArquivoLab a = LeSemTrava(); mexe(a); Dados.GravaJson(Nome, a); return a; });
        }

        public static Experimento Novo(string ajuste, string titulo, bool pedeReinicio, bool inverso, int porLado)
        {
            var e = new Experimento();
            e.Id = DateTime.Now.Ticks.ToString(); e.Criado = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
            e.Ajuste = ajuste; e.Titulo = titulo; e.PedeReinicio = pedeReinicio; e.Inverso = inverso; e.Passo = "antes";
            e.PorLado = Math.Max(Minimo, Math.Min(Maximo, porLado));
            Muda(a => { a.Atual = e; foreach (Experimento h in a.Historico) h.Visto = true; });
            Log.Escreve("lab", ajuste, "começou, " + e.PorLado + " de cada lado" + (inverso ? ", ao contrário" : ""));
            return e;
        }

        // Guarda uma medicao e passa para o proximo passo quando o lado fica completo
        public static ArquivoLab Guarda(MedidaLab m, string processo, string jogo)
        {
            return Muda(a =>
            {
                Experimento e = a.Atual;
                if (e == null || !e.Medindo || !m.Vale()) return;
                if (e.Processo == null) { e.Processo = processo; e.Jogo = jogo; }
                e.LadoAgora.Add(m);
                if (e.LadoAgora.Count < e.PorLado) return;
                if (e.Passo == "antes") { e.Passo = "mudar"; return; }
                e.Passo = "fim"; e.Terminou = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
                a.Atual = null;
                a.Historico.Insert(0, e);
                if (a.Historico.Count > 100) a.Historico.RemoveRange(100, a.Historico.Count - 100);
                Log.Escreve("lab", e.Ajuste, "terminou (" + e.Jogo + "): " + Resumo(Julga(e)));
            });
        }

        // Morreu, mudou de cena: tira a ultima medicao deste lado
        public static void DescartaUltima()
        {
            Muda(a =>
            {
                Experimento e = a.Atual;
                if (e == null) return;
                if (e.Passo == "mudar") e.Passo = "antes";
                if (e.Medindo && e.LadoAgora.Count > 0) e.LadoAgora.RemoveAt(e.LadoAgora.Count - 1);
                if (e.Antes.Count == 0) { e.Processo = null; e.Jogo = null; }
            });
        }

        // O ajuste foi aplicado (ou desfeito, no teste ao contrario)
        public static void Mudou()
        {
            Muda(a =>
            {
                if (a.Atual == null || a.Atual.Passo != "mudar") return;
                a.Atual.Passo = "depois"; a.Atual.Mudou = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
            });
        }

        public static void Cancela()
        {
            Para();
            Muda(a => { if (a.Atual != null) Log.Escreve("lab", a.Atual.Ajuste, "cancelado"); a.Atual = null; });
        }

        public static void MarcaVisto() { Muda(a => { foreach (Experimento e in a.Historico) e.Visto = true; }); }

        // Reiniciou para continuar um teste: a janela ja abre no Laboratorio
        public static bool EsperandoContinuar()
        {
            try
            {
                Experimento e = Le().Atual;
                DateTime t;
                return e != null && e.PedeReinicio && e.Passo == "depois" && e.Depois.Count == 0 && !e.FaltaReiniciar(Sistema.Boot) &&
                       DateTime.TryParse(e.Mudou, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) && (DateTime.Now - t).TotalDays < 3;
            }
            catch { return false; }
        }

        // Ultimo teste terminado deste ajuste (para o selo do cartao). Le o arquivo so quando ele muda.
        static ArquivoLab lido; static DateTime lidoEm;
        public static Experimento UltimoDe(string ajuste)
        {
            try
            {
                if (Exemplo != null) return Exemplo.Historico.FirstOrDefault(e => e.Ajuste == ajuste);
                if (Dados.Pasta == null || !File.Exists(Dados.Arquivo(Nome))) return null;
                DateTime t = File.GetLastWriteTimeUtc(Dados.Arquivo(Nome));
                if (lido == null || t != lidoEm) { lido = Le(); lidoEm = t; }
                return lido.Historico.FirstOrDefault(e => e.Ajuste == ajuste);
            }
            catch { return null; }
        }

        // ---- o que da para testar ----
        // null = da para testar; senao, o motivo
        public static string NaoTesta(Situacao s)
        {
            if (s.Estado == Estado.NaoSeAplica) return s.Motivo ?? "não se aplica a este PC";
            if (s.Estado == Estado.JaEstava) return "já estava assim antes do Sato_fps, então não dá para desligar por aqui e comparar";
            if (s.Reiniciar) return "mudou há pouco e espera o PC reiniciar; reinicie antes de testar";
            return null;
        }

        // O que nem promete mexer no jogo (so visual, privacidade, janela do Windows) nao aparece na lista
        public static bool MexeNoJogo(Ajuste a)
        {
            return a.Prova == "Pode piorar" || a.Efeitos.Any(x => x == "Mais FPS" || x == "Menos atraso" || x == "Menos coisa rodando");
        }

        public static bool Ligado(Ajuste a) { List<Op> ops = a.Ops(); return ops.Count > 0 && ops.All(o => o.NoAlvo()); }

        // ================= bipes =================
        // Som feito na hora (WAV na memoria): toca pela saida normal do Windows, junto com o som do jogo
        static readonly Dictionary<string, int[]> Bipes = new Dictionary<string, int[]> {     // Hz, ms, Hz, ms...
            { "comecou", new[] { 660, 110, 990, 160 } },
            { "terminou", new[] { 1175, 130, 0, 70, 1175, 130 } },
            { "completo", new[] { 784, 130, 988, 130, 1175, 130, 1568, 320 } },
            { "recusou", new[] { 300, 220, 220, 380 } } };

        public static byte[] Onda(string bipe, double volume)
        {
            const int hz = 22050;
            var amostras = new List<short>();
            int[] notas = Bipes[bipe];
            for (int n = 0; n < notas.Length; n += 2)
            {
                int total = hz * notas[n + 1] / 1000, rampa = hz / 200;      // 5 ms de rampa em cada ponta, para nao estalar
                for (int i = 0; i < total; i++)
                {
                    double forca = Math.Min(1, Math.Min(i, total - 1 - i) / (double)rampa);
                    amostras.Add((short)(short.MaxValue * volume * forca * Math.Sin(2 * Math.PI * notas[n] * i / hz)));
                }
            }
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms, System.Text.Encoding.ASCII);
            int bytes = amostras.Count * 2;
            w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVEfmt ".ToCharArray());
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(hz); w.Write(hz * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(bytes);
            foreach (short s in amostras) w.Write(s);
            w.Flush();
            return ms.ToArray();
        }

        public static void Toca(string bipe)
        {
            try { using (var s = new System.Media.SoundPlayer(new MemoryStream(Onda(bipe, 0.35)))) s.PlaySync(); }
            catch (Exception e) { Log.Escreve("lab", "bipe", e.Message); }
        }

        // ================= processo escondido =================
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr Janela; public uint Mensagem; public IntPtr W, L; public uint Tempo; public int X, Y; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr janela, int id, uint teclas, uint tecla);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr janela, int id);
        [DllImport("user32.dll")] static extern int GetMessageW(out MSG m, IntPtr janela, uint de, uint ate);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr janela, IntPtr id, uint ms, IntPtr funcao);
        const uint WM_HOTKEY = 0x0312, WM_TIMER = 0x0113, CtrlShiftSemRepetir = 0x0002 | 0x0004 | 0x4000, F10 = 0x79;
        const int SaiuAtalho = 2, SaiuAdmin = 3, SaiuSemTeste = 4;

        static string ArquivoParar { get { return Dados.Arquivo("parar-laboratorio"); } }

        // O processo do atalho (null = desligado)
        public static EstadoLab Rodando()
        {
            if (Exemplo != null) return ExemploEstado;
            if (Dados.Pasta == null || !File.Exists(Dados.Arquivo(NomeEstado))) return null;
            return Tranca(() =>
            {
                EstadoLab e = Dados.LeJson<EstadoLab>(NomeEstado);
                if (e != null && Vivo(e.Pid)) return e;
                try { File.Delete(Dados.Arquivo(NomeEstado)); } catch { }
                return null;
            });
        }

        static bool Vivo(int pid)
        {
            try { using (Process p = Process.GetProcessById(pid)) return !p.HasExited && p.ProcessName.Equals("Sato_fps", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        static void GravaEstado(EstadoLab e) { Tranca(() => { Dados.GravaJson(NomeEstado, e); return 0; }); }

        public static void Para()
        {
            if (Exemplo != null || Rodando() == null) return;
            try { File.WriteAllText(ArquivoParar, DateTime.Now.ToString("o")); } catch { }
        }

        // Liga o atalho Ctrl+Shift+F10 (abre o processo escondido)
        public static Resultado LigaAtalho()
        {
            if (!Sistema.EhAdmin) return Resultado.Falha("Abra o Sato_fps como administrador para medir.");
            for (int i = 0; i < 12 && File.Exists(ArquivoParar) && Rodando() != null; i++) Thread.Sleep(250);     // o anterior ainda esta saindo
            if (Rodando() != null) return Resultado.Sucesso("O atalho já está ligado.");
            if (MedirQualquer.Atual() != null) return Resultado.Falha("A página Medir FPS está com uma medição aberta. Cancele ela antes de usar o Laboratório.");
            try { File.Delete(ArquivoParar); } catch { }
            var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--laboratorio");
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi))
            {
                for (int i = 0; i < 30; i++)
                {
                    if (p.WaitForExit(200))
                        return Resultado.Falha(p.ExitCode == SaiuAtalho
                            ? "Outro programa já usa o atalho Ctrl+Shift+F10, então ele não ia chegar aqui. Feche o programa (gravador de tela, overlay ou app de teclado são os mais comuns) e tente de novo."
                            : "O atalho não ligou. Veja o acoes.log.");
                    if (Rodando() != null) return Resultado.Sucesso("Atalho ligado: Ctrl+Shift+F10.");
                }
            }
            return Resultado.Falha("O atalho não respondeu. Tente de novo.");
        }

        // Sato_fps.exe --laboratorio: espera o atalho e mede. Sai quando o lado fica completo, quando o
        // teste e cancelado ou depois de 40 minutos sem medir.
        public static int Roda()
        {
            if (!Sistema.EhAdmin) return SaiuAdmin;
            Experimento e = Le().Atual;
            if (e == null || !e.Medindo) return SaiuSemTeste;
            if (!RegisterHotKey(IntPtr.Zero, 1, CtrlShiftSemRepetir, F10))
            {
                Log.Escreve("lab", "atalho", "não registrou (código " + Marshal.GetLastWin32Error() + ")");
                return SaiuAtalho;
            }
            var s = new Sessao();
            try
            {
                s.Est.Pid = Process.GetCurrentProcess().Id; s.Est.Estado = "esperando";
                GravaEstado(s.Est);
                SetTimer(IntPtr.Zero, IntPtr.Zero, 500, IntPtr.Zero);
                MSG m;
                while (!s.Sair && GetMessageW(out m, IntPtr.Zero, 0, 0) > 0)
                {
                    if (m.Mensagem == WM_HOTKEY) s.Atalho();
                    else if (m.Mensagem == WM_TIMER) s.Tique();
                }
            }
            finally
            {
                s.Larga();
                UnregisterHotKey(IntPtr.Zero, 1);
                try { File.Delete(Dados.Arquivo(NomeEstado)); } catch { }
                try { File.Delete(ArquivoParar); } catch { }
            }
            return 0;
        }

        // A conta dos 60 segundos, separada do medidor para dar para testar
        public class Cronometro
        {
            public bool Contando;
            public double Medidos;
            double fora, procurando, janela;
            int quadros;

            // passou: segundos desde o ultimo tique. parece: este ritmo (quadros por segundo) e de jogo?
            // Devolve null (segue), comecou, sem-quadros, fora ou terminou.
            public string Tique(double passou, bool frente, int novos, Func<int, bool> parece)
            {
                if (!Contando)
                {
                    // o Windows entrega os quadros em blocos de ate 1 s: procura por ate 6 s
                    procurando += passou; janela += passou; quadros += novos;
                    if (janela < 0.9) return null;
                    Contando = frente && parece((int)(quadros / janela));
                    janela = 0; quadros = 0;
                    return Contando ? "comecou" : procurando > 6 ? "sem-quadros" : null;
                }
                if (frente) Medidos += passou; else fora += passou;
                return fora > 10 ? "fora" : Medidos >= SegundosMedicao ? "terminou" : null;
            }
        }

        class Sessao
        {
            public readonly EstadoLab Est = new EstadoLab();
            public bool Sair;
            readonly Stopwatch parado = Stopwatch.StartNew(), relogio = new Stopwatch();
            MedidorFps medidor;
            Cronometro conta;
            int pid;
            string processo;
            double ultimo;

            // O atalho comeca e para
            public void Atalho()
            {
                parado.Restart();
                if (medidor != null) { Recusa("Você parou a medição antes dos 60 segundos. Ela não contou."); return; }
                try
                {
                    string motivo = Prepara();
                    if (motivo != null) Recusa(motivo);
                }
                catch (Exception e) { Recusa("O medidor não ligou: " + Sistema.Explica(e)); }
            }

            // Confere tudo o que estragaria a comparacao. null = pode medir
            string Prepara()
            {
                Experimento e = Le().Atual;
                if (e == null || !e.Medindo) { Sair = true; return "Não há mais nada para medir agora."; }
                pid = MedidorFps.PidEmPrimeiroPlano();
                DateTime? abriu = null;
                try
                {
                    using (Process p = Process.GetProcessById(pid))
                    {
                        processo = p.ProcessName;
                        try { abriu = p.StartTime; } catch { }      // o anti-cheat pode negar: mede assim mesmo
                    }
                }
                catch { return "O jogo precisa estar na frente quando você aperta o atalho."; }
                if (MedidorFps.NaoEJogo(processo)) return "O jogo precisa estar na frente quando você aperta o atalho (na frente estava: " + processo + ").";
                if (e.Processo != null && !string.Equals(e.Processo, processo, StringComparison.OrdinalIgnoreCase))
                    return "Este teste começou em " + (e.Jogo ?? e.Processo) + ". Os dois lados precisam ser no mesmo jogo.";
                if (abriu.HasValue && (DateTime.Now - abriu.Value).TotalSeconds < SegundosJogoAberto)
                    return "O jogo acabou de abrir. Jogue 2 minutos antes de medir: a primeira medição costuma sair diferente das outras.";
                if (e.FaltaReiniciar(Sistema.Boot)) return "Falta reiniciar o PC para o ajuste valer.";
                Ajuste a = e.EhHard ? null : Catalogo.Busca(e.Ajuste);
                if (!e.EhHard && a == null) return "Este ajuste não existe mais no app. Cancele o teste.";
                if (a != null && Ligado(a) != e.ComAjuste)
                    return e.ComAjuste ? "O ajuste não está ligado, e este lado é o que mede com ele." : "O ajuste está ligado, e este lado é o que mede sem ele.";
                if (MedirQualquer.Atual() != null || File.Exists(ModoJogo.ArquivoSessao))
                    return "O modo jogo ou a página Medir FPS já está medindo. Abra o jogo sem eles para usar o Laboratório.";
                medidor = new MedidorFps();
                medidor.MudaAlvo(pid);
                conta = new Cronometro();
                relogio.Restart(); ultimo = 0;
                return null;
            }

            public void Tique()
            {
                if (File.Exists(ArquivoParar)) { Sair = true; return; }
                if (medidor == null)
                {
                    if (parado.Elapsed.TotalMinutes > MinutosParado) { Log.Escreve("lab", "atalho", "desligou: " + MinutosParado + " minutos sem medir"); Sair = true; }
                    return;
                }
                parado.Restart();
                double agora = relogio.Elapsed.TotalSeconds, passou = agora - ultimo;
                ultimo = agora;
                bool frente = MedidorFps.PidEmPrimeiroPlano() == pid;
                int novos; medidor.Contagem().TryGetValue(pid, out novos);
                switch (conta.Tique(passou, frente, novos, ritmo => MedidorFps.PareceJogo(pid, ritmo)))
                {
                    case "comecou":
                        medidor.Contando = true;
                        Est.Aviso = null; Est.Contados = 0; Muda("medindo");
                        ThreadPool.QueueUserWorkItem(x => Toca("comecou"));     // sem segurar a contagem
                        return;
                    case "sem-quadros": Recusa("Não vi quadros deste programa. Jogos em Vulkan ou OpenGL não aparecem para o medidor."); return;
                    case "fora": Recusa("O jogo saiu da frente por mais de 10 segundos. A medição não contou."); return;
                    case "terminou": Termina(); return;
                }
                if (conta.Contando && medidor.Contando != frente) { medidor.Contando = frente; Est.Contados = conta.Medidos; Muda(frente ? "medindo" : "pausado"); }
            }

            void Termina()
            {
                medidor.Contando = false;
                medidor.Dispose();
                ResultadoFps r = medidor.Resultado();
                string jogo = MedidorFps.NomeDoJogo(pid);
                if (r == null || r.Segundos < SegundosMedicao * 0.85) { Recusa("Teve carregamento, pausa ou menu parado no meio. A medição não contou."); return; }
                if (r.Perdidos > r.Quadros / 50) { Recusa("O Windows perdeu parte dos quadros. A medição não contou."); return; }
                Larga();
                Log.Escreve("lab", "medir", jogo + ": média " + (int)r.Media + ", 1% low " + (int)r.Low1 + ", " + r.Engasgos + " travadinhas, " + (int)r.Segundos + " s");
                ArquivoLab a = Guarda(MedidaLab.De(r), processo, jogo);
                bool completo = a.Atual == null || !a.Atual.Medindo;
                Est.Aviso = null; Est.Contados = 0; Muda("esperando");
                Toca(completo ? "completo" : "terminou");
                Sair = completo;
            }

            void Recusa(string motivo)
            {
                Larga();
                Est.Aviso = motivo; Est.Contados = 0; Muda("esperando");
                Log.Escreve("lab", "recusou", motivo);
                Toca("recusou");
            }

            void Muda(string estado)
            {
                Est.Estado = estado; Est.Desde = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
                try { GravaEstado(Est); } catch { }
            }

            public void Larga()
            {
                if (medidor != null) { medidor.Dispose(); medidor = null; }
            }
        }
    }
}
