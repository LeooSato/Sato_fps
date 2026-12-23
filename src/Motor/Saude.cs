using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;

namespace Sato_fps
{
    public enum Nivel { Problema, Atencao, SemLeitura, Bom }     // nesta ordem na tela

    public class ItemSaude
    {
        public string Id, Titulo, Icone;
        public Nivel Estado;
        public string Valor;        // o que foi lido
        public string Texto;        // o que significa
        public string Fazer;        // o que fazer (null = nada)
    }

    public enum TipoQueda { TelaAzul, Botao, SemRegistro }

    public class Queda
    {
        public DateTime Voltou;                             // o Windows ligou de novo (hora do evento 41)
        public DateTime? Botao, Sinal, Ligou, Acordou;      // Sinal: ultima hora em que o Windows estava vivo com certeza
        public TipoQueda Tipo;
        public long Codigo;                                 // da tela azul
        public bool Suspensao;                              // SleepInProgress: suspendendo ou voltando quando parou
        public List<string> Perto = new List<string>();     // erros anotados perto da queda
        public DateTime Quando { get { return Botao.HasValue && (!Sinal.HasValue || Botao > Sinal) ? Botao.Value : Sinal ?? Voltou; } }
        public bool DepoisDeAcordar { get { return Acordou.HasValue && Sinal.HasValue && Sinal.Value - Acordou.Value < TimeSpan.FromMinutes(10); } }
    }

    // Um evento do Windows que interessa: queda, sinal, telaazul, ligou, acordou, whea, video ou disco
    public class EventoPc
    {
        public string Tipo;
        public DateTime Quando;
        public DateTime? Vivo;      // "sinal": a ultima hora anotada antes de cair
        public long Codigo;
        public bool Grave;
        public Queda Queda;
        public EventoPc() { }
        public EventoPc(string tipo, DateTime quando) { Tipo = tipo; Quando = quando; }
    }

    public class SaudeNvme
    {
        public int Alerta, Graus, Reserva, ReservaMinima, Gasto;
        public ulong Erros, Horas;
    }

    public class LeituraSaude
    {
        public List<ItemSaude> Itens;
        public List<Queda> Quedas;          // da mais nova para a mais antiga; null = nao deu para ler
        public int Recentes { get { return Quedas == null ? 0 : Quedas.Count(q => q.Voltou > DateTime.Now.AddDays(-Saude.DiasRecente)); } }
    }

    // Saude do PC: so le. Cada item e independente: se um falhar, os outros aparecem.
    public static class Saude
    {
        public const int DiasRecente = 30, DiasHistorico = 90;

        // ---- para as outras telas ----
        static readonly object trava = new object();
        static List<Queda> recentes;

        // O PC parou de repente nos ultimos 30 dias sem o Windows anotar o motivo (nem tela azul, nem botao)?
        // Le uma vez so: o evento 41 nasce quando o Windows liga, entao nao muda com o app aberto. Sem leitura = false.
        public static bool QuedaSemExplicacao() { return Recentes().Any(q => q.Tipo == TipoQueda.SemRegistro); }

        // Qualquer queda nos ultimos 30 dias, com ou sem motivo anotado
        public static bool QuedaRecente() { return Recentes().Count > 0; }

        static List<Queda> Recentes()
        {
            if (Sistema.Simulado) return new List<Queda>();
            lock (trava)
            {
                if (recentes != null) return recentes;
                try { return recentes = MontaQuedas(LeLog("System", "*[System[" + Kp41 + " and " + Desde(DiasRecente) + "]]", 200).Select(x => DeXml(x, null)).Where(e => e != null)); }
                catch (Exception e) { Log.Escreve("saude", "quedas", e.Message); return new List<Queda>(); }
            }
        }

        // ---- tudo de uma vez, em paralelo ----
        const int LimiteMs = 12000;

        // deNovo: repete tambem o teste do processador, que leva 1 segundo e fica guardado
        public static LeituraSaude Le(bool deNovo)
        {
            var gpu = new Lazy<InfoGpu>(() => Hardware.GpuPrincipal());
            var quedas = new Lazy<List<Queda>>(LeQuedas);
            var falhas = new Lazy<List<EventoPc>>(() => LeFalhas(gpu.Value));
            Func<bool> cai = () => { try { return quedas.Value.Any(q => q.Voltou > DateTime.Now.AddDays(-DiasRecente)); } catch { return false; } };
            var l = new LeituraSaude();
            l.Itens = EmParalelo(new[] {
                Tarefa("quedas", "Desligamentos inesperados", Icones.Ligar, () => ItemQuedas(quedas.Value, DateTime.Now, RegistroTelaAzulDesligado())),
                Tarefa("video-falhas", "Falhas do driver de vídeo", Icones.Video, () => ItemFalhasVideo(falhas.Value, LeRelatoriosVideo(), DateTime.Now)),
                Tarefa("whea", "Erros de hardware", Icones.Chip, () => ItemWhea(falhas.Value)),
                Tarefa("disco", "Saúde do disco", Icones.Disco, () => LeDiscos(falhas.Value.Count(e => e.Tipo == "disco"))),
                Tarefa("espaco", "Espaço livre", Icones.Pasta, LeEspaco),
                Tarefa("trim", "TRIM do SSD", Icones.Vassoura, () => ItemTrim(Registro.LeInt(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Control\FileSystem", "DisableDeleteNotification"))),
                Tarefa("boost", "Boost do processador", Icones.Chip, () => LeBoost(deNovo, cai)),
                Tarefa("ram-canais", "Canais da memória", Icones.Equalizador, LeCanais),
                Tarefa("ram-velocidade", "Velocidade da memória", Icones.Velocidade, () => { InfoRam r = Hardware.Ram(); return ItemVelocidade(r.VelocidadeAtual, r.VelocidadeKit, cai()); }),
                Tarefa("driver", "Driver de vídeo", Icones.Baixar, () => LeDriver(gpu.Value)),
                Tarefa("pcie", "Encaixe da placa de vídeo", Icones.Video, () => LePcie(gpu.Value)),
                Tarefa("saida", "Onde o monitor está ligado", Icones.Monitor, LeSaida),
                Tarefa("hz", "Frequência do monitor", Icones.Monitor, () => { InfoMonitor m = Hardware.Monitor(); return ItemHz(m.HzAtual, m.HzMaxNaResolucao); }),
                Tarefa("rebar", "Resizable BAR", Icones.Raio, () => { InfoGpu g = gpu.Value; return g == null ? null : ItemRebar(g.Nome, MaiorBar(g.PnpId), g.MemoriaMB, cai()); }),
                Tarefa("rede", "Rede", Icones.Rede, LeRede),
                Tarefa("ligado", "Tempo ligado", Icones.Relogio, () => ItemLigado(DateTime.Now - Sistema.Boot, ReinicioPendente(), Registro.LeInt(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled") == 1)),
            }, LimiteMs);
            try { if (quedas.IsValueCreated) l.Quedas = quedas.Value; } catch { }
            return l;
        }

        public class Leitura
        {
            public string Id, Titulo, Icone;
            public Func<ItemSaude> Le;          // devolve null quando o item nao serve para este PC
        }

        public static Leitura Tarefa(string id, string titulo, string icone, Func<ItemSaude> le)
        {
            var t = new Leitura(); t.Id = id; t.Titulo = titulo; t.Icone = icone; t.Le = le;
            return t;
        }

        // Cada leitura num fio proprio: a que falha ou demora demais vira "nao deu para ler" e as outras seguem
        public static List<ItemSaude> EmParalelo(IList<Leitura> leituras, int limiteMs)
        {
            var relogio = Stopwatch.StartNew();
            var fios = leituras.Select(t => Task.Factory.StartNew<ItemSaude>(t.Le, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToList();
            var itens = new List<ItemSaude>();
            for (int i = 0; i < leituras.Count; i++)
            {
                ItemSaude r;
                try
                {
                    if (!fios[i].Wait((int)Math.Max(1, limiteMs - relogio.ElapsedMilliseconds))) r = SemLeitura("O Windows demorou demais para responder.");
                    else r = fios[i].Result;
                }
                catch (AggregateException e)
                {
                    Exception raiz = e.GetBaseException();
                    Log.Escreve("saude", leituras[i].Id, raiz.Message);
                    r = SemLeitura("A leitura falhou: " + Sistema.Explica(raiz).TrimEnd('.') + ".");
                }
                if (r == null) continue;
                r.Id = leituras[i].Id; r.Icone = leituras[i].Icone;
                if (r.Titulo == null) r.Titulo = leituras[i].Titulo;
                itens.Add(r);
            }
            return itens;
        }

        static ItemSaude Item(Nivel estado, string valor, string texto, string fazer)
        {
            var i = new ItemSaude(); i.Estado = estado; i.Valor = valor; i.Texto = texto; i.Fazer = fazer;
            return i;
        }

        static ItemSaude SemLeitura(string texto) { return Item(Nivel.SemLeitura, "Não deu para ler", texto, null); }

        static string Quantos(long n, string um, string varios) { return n.ToString("#,0", Br) + " " + (n == 1 ? um : varios); }
        static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

        static string DiaHora(DateTime d) { return d.ToString("dd/MM 'às' HH:mm"); }

        static List<ManagementObject> Wmi(string escopo, string consulta)
        {
            using (var b = new ManagementObjectSearcher(new ManagementScope(escopo), new ObjectQuery(consulta)))
                return b.Get().Cast<ManagementObject>().ToList();
        }

        // ================= quedas (evento 41) =================
        const string Kp41 = "Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41";

        static string Desde(int dias) { return "TimeCreated[timediff(@SystemTime) <= " + (long)dias * 86400000 + "]"; }

        // Do mais novo para o mais antigo
        static List<string> LeLog(string log, string consulta, int maximo)
        {
            var l = new List<string>();
            var q = new EventLogQuery(log, PathType.LogName, consulta);
            q.ReverseDirection = true;
            using (var leitor = new EventLogReader(q))
                while (l.Count < maximo)
                    using (EventRecord e = leitor.ReadEvent())
                    {
                        if (e == null) break;
                        l.Add(e.ToXml());
                    }
            return l;
        }

        static List<Queda> LeQuedas()
        {
            string de = Desde(DiasHistorico + 5);       // folga: o boot anterior a primeira queda
            string c = "*[System[" + de + " and ((" + Kp41 + ") or (Provider[@Name='EventLog'] and EventID=6008) or " +
                       "(Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and EventID=1001) or (Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12) or " +
                       "(Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1) or Provider[@Name='Microsoft-Windows-WHEA-Logger'] or (Provider[@Name='Display'] and EventID=4101))]]";
            var eventos = LeLog("System", c, 5000).Select(x => DeXml(x, null)).Where(e => e != null).ToList();
            try { eventos.AddRange(LeRelatoriosVideo().Select(d => new EventoPc("video", d))); } catch { }
            return MontaQuedas(eventos).Where(q => q.Voltou > DateTime.Now.AddDays(-DiasHistorico)).ToList();
        }

        // Erros de video, WHEA e disco dos ultimos 90 dias
        static List<EventoPc> LeFalhas(InfoGpu gpu)
        {
            string servico = gpu == null ? null : Registro.LeTexto(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Enum\" + gpu.PnpId, "Service");
            var nomes = DriversDeVideo.Concat(DriversDeDisco).ToList();
            if (servico != null && Regex.IsMatch(servico, @"^[\w.\-]+$")) nomes.Add(servico);
            string c = "*[System[" + Desde(DiasHistorico) + " and (Provider[@Name='Microsoft-Windows-WHEA-Logger'] or (Provider[@Name='Display'] and EventID=4101) or " +
                       "((Level=1 or Level=2 or Level=3) and Provider[" + string.Join(" or ", nomes.Distinct().Select(n => "@Name='" + n + "'")) + "]))]]";
            return LeLog("System", c, 5000).Select(x => DeXml(x, servico)).Where(e => e != null).ToList();
        }

        static readonly string[] DriversDeVideo = { "nvlddmkm", "amdkmdag", "amdwddmg", "atikmdag", "igfx", "igfxn", "igfxnd" };
        static readonly string[] DriversDeDisco = { "disk", "stornvme", "storahci" };

        // Le o XML de um evento do log Sistema. Null = nao interessa.
        public static EventoPc DeXml(string xml, string servicoVideo)
        {
            var doc = new XmlDocument(); doc.XmlResolver = null; doc.LoadXml(xml);
            XmlElement raiz = doc.DocumentElement, s = Filho(raiz, "System");
            if (s == null) return null;
            string fonte = Filho(s, "Provider").GetAttribute("Name");
            int id = int.Parse(Filho(s, "EventID").InnerText, CultureInfo.InvariantCulture), nivel = Filho(s, "Level") == null ? 0 : int.Parse(Filho(s, "Level").InnerText, CultureInfo.InvariantCulture);
            DateTime quando = DateTime.Parse(Filho(s, "TimeCreated").GetAttribute("SystemTime"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal).ToLocalTime();
            XmlElement dados = Filho(raiz, "EventData");
            switch (fonte)
            {
                case "Microsoft-Windows-Kernel-Power":
                    if (id != 41) return null;
                    var e = new EventoPc("queda", quando);
                    e.Queda = Classifica(dados, quando);
                    return e;
                case "EventLog":
                    if (id != 6008) return null;
                    var v = new EventoPc("sinal", quando);
                    v.Vivo = HoraDo6008(dados == null || Filho(dados, "Binary") == null ? null : Filho(dados, "Binary").InnerText.Trim());
                    return v;
                case "Microsoft-Windows-WER-SystemErrorReporting":
                    if (id != 1001) return null;
                    var t = new EventoPc("telaazul", quando);
                    Match m = Regex.Match(dados == null ? "" : dados.InnerText, "0x([0-9a-fA-F]{1,8})");
                    if (m.Success) t.Codigo = Convert.ToInt64(m.Groups[1].Value, 16);
                    return t;
                case "Microsoft-Windows-Kernel-General": return id == 12 ? new EventoPc("ligou", quando) : null;
                case "Microsoft-Windows-Power-Troubleshooter": return id == 1 ? new EventoPc("acordou", quando) : null;
                case "Microsoft-Windows-WHEA-Logger":
                    if (nivel == 0 || nivel > 3) return null;
                    var w = new EventoPc("whea", quando); w.Codigo = id; w.Grave = nivel <= 2;
                    return w;
                case "Display": return id == 4101 ? new EventoPc("video", quando) : null;
            }
            if (nivel < 1 || nivel > 3) return null;
            if (DriversDeDisco.Contains(fonte, StringComparer.OrdinalIgnoreCase)) return new EventoPc("disco", quando);
            // avisos do driver de video sao rotina; so contam os erros
            bool video = DriversDeVideo.Contains(fonte, StringComparer.OrdinalIgnoreCase) || string.Equals(fonte, servicoVideo, StringComparison.OrdinalIgnoreCase);
            return video && nivel <= 2 ? new EventoPc("video", quando) : null;
        }

        static XmlElement Filho(XmlElement pai, string nome) { return pai.ChildNodes.OfType<XmlElement>().FirstOrDefault(x => x.LocalName == nome); }

        // Regra da Microsoft para o evento 41: BugcheckCode (em decimal) diferente de zero = tela azul;
        // PowerButtonTimestamp diferente de zero = botao segurado; tudo zero nao separa falta de energia de travamento.
        static Queda Classifica(XmlElement dados, DateTime quando)
        {
            var q = new Queda(); q.Voltou = quando; q.Tipo = TipoQueda.SemRegistro;
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (dados != null)
                foreach (XmlElement x in dados.ChildNodes.OfType<XmlElement>().Where(x => x.HasAttribute("Name"))) d[x.GetAttribute("Name")] = x.InnerText.Trim();
            long botao = Numero(d, "PowerButtonTimestamp");
            q.Codigo = Numero(d, "BugcheckCode");
            q.Suspensao = Numero(d, "SleepInProgress") != 0;
            if (botao > 0) try { q.Botao = DateTime.FromFileTimeUtc(botao).ToLocalTime(); } catch (ArgumentOutOfRangeException) { }
            if (q.Codigo != 0) q.Tipo = TipoQueda.TelaAzul;
            else if (botao != 0 || Numero(d, "LongPowerButtonPressDetected") != 0) q.Tipo = TipoQueda.Botao;
            return q;
        }

        // "0", "159", "0x9f", "true" ou "false"
        static long Numero(Dictionary<string, string> d, string nome)
        {
            string v; long n;
            if (!d.TryGetValue(nome, out v)) return 0;
            if (v.Equals("true", StringComparison.OrdinalIgnoreCase)) return 1;
            if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return long.TryParse(v.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n) ? n : 0;
            return long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
        }

        // O 6008 guarda a ultima hora em que o Windows estava vivo: dois SYSTEMTIME seguidos, o segundo em UTC.
        // Ele anota so de tempos em tempos, entao a queda foi entre essa hora e a volta.
        static DateTime? HoraDo6008(string hex)
        {
            if (hex == null || hex.Length < 64) return null;
            try
            {
                var p = new int[8];
                for (int i = 0; i < 8; i++) p[i] = Convert.ToInt32(hex.Substring(32 + i * 4 + 2, 2) + hex.Substring(32 + i * 4, 2), 16);
                return new DateTime(p[0], p[1], p[3], p[4], p[5], p[6], DateTimeKind.Utc).ToLocalTime();
            }
            catch (FormatException) { return null; }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        // Junta cada queda com o que aconteceu em volta dela. Devolve da mais nova para a mais antiga.
        public static List<Queda> MontaQuedas(IEnumerable<EventoPc> eventos)
        {
            var todos = eventos.OrderBy(e => e.Quando).ToList();
            var l = new List<Queda>();
            foreach (EventoPc e in todos.Where(x => x.Tipo == "queda"))
            {
                Queda q = e.Queda;
                EventoPc boot = todos.LastOrDefault(x => x.Tipo == "ligou" && x.Quando <= q.Voltou && q.Voltou - x.Quando < TimeSpan.FromMinutes(10));
                DateTime inicio = boot == null ? q.Voltou : boot.Quando;
                EventoPc antes = todos.LastOrDefault(x => x.Tipo == "ligou" && x.Quando < inicio);
                if (antes != null) q.Ligou = antes.Quando;
                EventoPc acordou = todos.LastOrDefault(x => x.Tipo == "acordou" && x.Quando < inicio && (antes == null || x.Quando > antes.Quando));
                if (acordou != null) q.Acordou = acordou.Quando;
                EventoPc sinal = todos.FirstOrDefault(x => x.Tipo == "sinal" && x.Quando >= q.Voltou && x.Quando - q.Voltou < TimeSpan.FromMinutes(10));
                DateTime? vivo = sinal == null || sinal.Vivo > inicio ? null : sinal.Vivo;
                foreach (DateTime? d in new[] { q.Ligou, q.Acordou }) if (d.HasValue && (!vivo.HasValue || d > vivo)) vivo = d;
                q.Sinal = vivo;
                if (q.Codigo == 0)
                {
                    // as vezes o codigo so sai no evento da tela azul, gravado logo depois de ligar
                    EventoPc azul = todos.FirstOrDefault(x => x.Tipo == "telaazul" && x.Quando >= inicio && x.Quando - q.Voltou < TimeSpan.FromMinutes(15));
                    if (azul != null) { q.Tipo = TipoQueda.TelaAzul; q.Codigo = azul.Codigo; }
                }
                DateTime de = q.Quando.AddMinutes(-30), ate = q.Voltou.AddMinutes(10);
                foreach (var g in todos.Where(x => (x.Tipo == "video" || x.Tipo == "whea") && x.Quando >= de && x.Quando <= ate).GroupBy(x => x.Tipo))
                    q.Perto.Add((g.Key == "video" ? "falha do driver de vídeo" : "erro de hardware (WHEA)") + " em " + DiaHora(g.First().Quando));
                l.Add(q);
            }
            l.Reverse();
            return l;
        }

        static bool RegistroTelaAzulDesligado() { return Registro.LeInt(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Control\CrashControl", "CrashDumpEnabled") == 0; }

        public static ItemSaude ItemQuedas(List<Queda> quedas, DateTime agora, bool registroDesligado)
        {
            var r = quedas.Where(q => q.Voltou > agora.AddDays(-DiasRecente)).ToList();
            string historico = quedas.Count > r.Count ? " Em " + DiasHistorico + " dias foram " + quedas.Count + "." : "";
            if (r.Count == 0)
                return Item(Nivel.Bom, "Nenhum em " + DiasRecente + " dias", quedas.Count == 0 ? "O Windows não anotou nenhum desligamento inesperado." : "O PC está estável há mais de um mês." + historico, null);
            int azul = r.Count(q => q.Tipo == TipoQueda.TelaAzul), botao = r.Count(q => q.Tipo == TipoQueda.Botao), nada = r.Count - azul - botao;
            var partes = new List<string>();
            if (azul > 0) partes.Add(azul + " com tela azul");
            if (botao > 0) partes.Add(botao + " com o botão de ligar segurado");
            if (nada > 0) partes.Add(nada + " sem registro");
            string texto = Junta(partes) + "." + historico;
            if (nada > 0) texto += " Sem registro quer dizer que o PC parou de repente. Pode ser energia cortada, fonte ou travamento: os registros não separam um do outro.";
            if (registroDesligado) texto += " O registro de tela azul está desligado neste PC, então uma tela azul também apareceria como sem registro.";
            int acordou = r.Count(q => q.DepoisDeAcordar);
            if (acordou > 1) texto += " Em " + acordou + ", o último sinal do PC foi logo depois de voltar da suspensão.";
            string fazer = "Tire overclock e perfil de memória (D.O.C.P. ou XMP) por uns dias e veja se para de acontecer. Depois confira a tomada, os cabos da fonte e a temperatura, e rode o teste de memória da página Início." +
                           (acordou > 1 ? " Enquanto isso, prefira desligar em vez de suspender." : "");
            return Item(nada + azul >= 3 ? Nivel.Problema : Nivel.Atencao, Quantos(r.Count, "queda", "quedas") + " em " + DiasRecente + " dias", texto, fazer);
        }

        static string Junta(IList<string> partes)
        {
            return partes.Count < 2 ? string.Concat(partes) : string.Join(", ", partes.Take(partes.Count - 1)) + " e " + partes[partes.Count - 1];
        }

        public static string TituloQueda(Queda q)
        {
            switch (q.Tipo)
            {
                case TipoQueda.TelaAzul: return "Tela azul" + (q.Codigo == 0 ? "" : " 0x" + q.Codigo.ToString("X"));
                case TipoQueda.Botao: return "Botão de ligar segurado";
                default: return "Sem registro";
            }
        }

        // O que se sabe de uma queda, em frases curtas
        public static string ContaQueda(Queda q)
        {
            var f = new List<string>();
            Func<DateTime, string> hora = d => d.Date == q.Quando.Date ? "às " + d.ToString("HH:mm") : "em " + DiaHora(d);
            if (q.Tipo == TipoQueda.TelaAzul) { string nome = NomeTelaAzul(q.Codigo); if (nome != null) f.Add("Costuma ser " + nome + "."); }
            if (q.Tipo == TipoQueda.Botao) f.Add("Normalmente se faz isso quando o PC trava. O PC ligou de novo " + hora(q.Voltou) + ".");
            else f.Add(q.Sinal.HasValue ? "Parou entre " + q.Sinal.Value.ToString("HH:mm") + " e a volta, " + hora(q.Voltou) + "." : "O PC ligou de novo " + hora(q.Voltou) + ".");
            if (q.DepoisDeAcordar) f.Add("Tinha voltado da suspensão " + hora(q.Acordou.Value) + ".");
            // com o botao, a suspensao costuma ser efeito do proprio aperto, antes de segurar
            else if (q.Suspensao && q.Tipo != TipoQueda.Botao) f.Add("O PC estava entrando ou saindo da suspensão.");
            if (q.Perto.Count > 0) f.Add("Perto dessa hora: " + Junta(q.Perto) + ".");
            return string.Join(" ", f);
        }

        // Codigos mais comuns, da lista de bug checks da Microsoft
        public static string NomeTelaAzul(long codigo)
        {
            switch (codigo)
            {
                case 0x0A: case 0xD1: case 0x3B: case 0x7E: case 0x1E: case 0x139: return "falha em um driver ou no Windows";
                case 0x1A: case 0x50: case 0x4E: return "erro de memória ou de driver";
                case 0x9F: return "driver que não aceitou suspender ou acordar";
                case 0x116: case 0x117: case 0x119: return "driver de vídeo parou de responder";
                case 0x124: return "erro de hardware avisado pelo processador";
                case 0x101: return "um núcleo do processador parou de responder";
                case 0x133: return "driver que demorou demais";
                case 0xEF: return "processo essencial do Windows fechou";
                case 0xF4: case 0x7A: case 0x77: return "erro ao ler o disco";
                default: return null;
            }
        }

        // ================= falhas do driver de video =================
        // O Windows 10 e 11 guardam um relatorio (LiveKernelEvent) quando o driver de video falha, mesmo sem evento 4101
        static List<DateTime> LeRelatoriosVideo()
        {
            string c = "*[System[Provider[@Name='Windows Error Reporting'] and EventID=1001]] and *[EventData[Data[@Name='EventName']='LiveKernelEvent']]";
            return RelatoriosVideo(LeLog("Application", c, 5000));
        }

        // O mesmo relatorio volta ao log a cada tentativa de envio: conta pelo arquivo, que tem a hora no nome
        // (AMD_WATCHDOG-20261211-0115.dmp). Dois arquivos do mesmo minuto sao uma falha so.
        public static List<DateTime> RelatoriosVideo(IEnumerable<string> xmls)
        {
            var l = new List<DateTime>();
            foreach (string x in xmls)
            {
                Match m = Regex.Match(x, @"\\LiveKernelReports\\(?:[^\\<]*WATCHDOG[^\\<]*\\|NV[^\\<]*\\)?[^\\<]*?(?:WATCHDOG|NV)[^\\<]*?-(\d{8}-\d{4})", RegexOptions.IgnoreCase);
                DateTime d;
                if (!m.Success || !DateTime.TryParseExact(m.Groups[1].Value, "yyyyMMdd-HHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                if (!l.Any(o => Math.Abs((o - d).TotalMinutes) <= 2)) l.Add(d);
            }
            return l.OrderByDescending(d => d).ToList();
        }

        public static ItemSaude ItemFalhasVideo(List<EventoPc> eventos, List<DateTime> relatorios, DateTime agora)
        {
            var todas = new List<DateTime>();
            foreach (DateTime d in eventos.Where(e => e.Tipo == "video").Select(e => e.Quando).Concat(relatorios).Where(d => d > agora.AddDays(-DiasHistorico)).OrderByDescending(d => d))
                if (todas.Count == 0 || (todas[todas.Count - 1] - d).TotalMinutes > 2) todas.Add(d);
            if (todas.Count == 0) return Item(Nivel.Bom, "Nenhuma em " + DiasHistorico + " dias", "O driver da placa de vídeo não falhou.", null);
            return Item(todas.Count(d => d > agora.AddDays(-DiasRecente)) >= 3 ? Nivel.Problema : Nivel.Atencao, Quantos(todas.Count, "falha", "falhas") + " em " + DiasHistorico + " dias",
                (todas.Count == 1 ? "Foi em " : "A última foi em ") + DiaHora(todas[0]) + ". O driver falhou e o Windows guardou um relatório. Às vezes a tela pisca ou fica preta; às vezes não dá para notar.",
                "Se acontecer jogando, tire o overclock da placa e instale o driver de novo pelo site do fabricante, com a opção de instalação limpa.");
        }

        // ================= erros de hardware (WHEA) =================
        public static ItemSaude ItemWhea(List<EventoPc> eventos)
        {
            var w = eventos.Where(e => e.Tipo == "whea").OrderByDescending(e => e.Quando).ToList();
            int graves = w.Count(e => e.Grave);
            if (w.Count == 0) return Item(Nivel.Bom, "Nenhum em " + DiasHistorico + " dias", "Processador, memória e PCIe não avisaram nenhum erro ao Windows.", null);
            return Item(graves > 0 ? Nivel.Problema : Nivel.Atencao, Quantos(w.Count, "erro", "erros") + " em " + DiasHistorico + " dias" + (graves > 0 && graves < w.Count ? ", " + Quantos(graves, "grave", "graves") : ""),
                "O próprio hardware avisou o Windows (WHEA). O último foi em " + DiaHora(w[0].Quando) + "." + (graves == 0 ? " Todos foram corrigidos na hora, sem perder nada." : ""),
                "Tire overclock, undervolt e perfil de memória e veja se continua. Se continuar, atualize a BIOS e procure assistência.");
        }

        // ================= disco =================
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string nome, uint acesso, uint divide, IntPtr seguranca, uint modo, uint opcoes, IntPtr modelo);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, uint codigo, byte[] entrada, int tamEntrada, byte[] saida, int tamSaida, out int lidos, IntPtr ov);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        // Pagina de saude do NVMe (log 02h), pela consulta que a Microsoft documenta. Nao precisa de administrador.
        static SaudeNvme LeNvme(string numero)
        {
            IntPtr h = CreateFileW(@"\\.\PhysicalDrive" + numero, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h == new IntPtr(-1)) return null;
            try
            {
                // STORAGE_PROPERTY_QUERY (8) + STORAGE_PROTOCOL_SPECIFIC_DATA (40) + 512 do log
                var b = new byte[560];
                int[] campos = { 50 /* StorageDeviceProtocolSpecificProperty */, 0, 3 /* NVMe */, 2 /* log */, 2 /* saude */, 0, 40, 512 };
                for (int i = 0; i < campos.Length; i++) BitConverter.GetBytes(campos[i]).CopyTo(b, i * 4);
                int lidos;
                if (!DeviceIoControl(h, 0x2D1400 /* IOCTL_STORAGE_QUERY_PROPERTY */, b, b.Length, b, b.Length, out lidos, IntPtr.Zero) || lidos < b.Length) return null;
                return LogNvme(b, 48);
            }
            finally { CloseHandle(h); }
        }

        public static SaudeNvme LogNvme(byte[] b, int o)
        {
            var s = new SaudeNvme();
            s.Alerta = b[o]; s.Graus = BitConverter.ToUInt16(b, o + 1) - 273; s.Reserva = b[o + 3]; s.ReservaMinima = b[o + 4]; s.Gasto = b[o + 5];
            s.Horas = BitConverter.ToUInt64(b, o + 128); s.Erros = BitConverter.ToUInt64(b, o + 160);
            return s;
        }

        static ItemSaude LeDiscos(int errosNoWindows)
        {
            var itens = new List<ItemSaude>();
            foreach (ManagementObject d in Wmi(@"\\.\root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk"))
            {
                int barramento = Convert.ToInt32(d["BusType"] ?? 0), midia = Convert.ToInt32(d["MediaType"] ?? 0);
                if (barramento == 7 || barramento == 14 || barramento == 15) continue;      // USB e discos virtuais
                SaudeNvme n = barramento == 17 ? LeNvme(Convert.ToString(d["DeviceId"])) : null;
                int? desgaste = n != null ? n.Gasto : midia == 4 ? DesgasteSata(d) : null;
                itens.Add(ItemDisco(Convert.ToString(d["FriendlyName"]).Trim(), midia == 3, Convert.ToInt32(d["HealthStatus"] ?? 5), n, desgaste, errosNoWindows));
            }
            if (itens.Count == 0) return SemLeitura("O Windows não listou os discos.");
            // varios discos viram um item: o pior manda, e o valor mostra todos
            ItemSaude pior = itens.OrderBy(i => i.Estado).First();
            if (itens.Count > 1) pior.Valor = string.Join(" · ", itens.Select(i => i.Titulo + ": " + i.Valor));
            else pior.Texto = pior.Titulo + ". " + pior.Texto;
            pior.Titulo = null;
            return pior;
        }

        // SSD SATA: o Windows so responde para administrador
        static int? DesgasteSata(ManagementObject disco)
        {
            try
            {
                foreach (ManagementObject c in disco.GetRelated("MSFT_StorageReliabilityCounter"))
                    if (c["Wear"] != null) return Convert.ToInt32(c["Wear"]);
            }
            catch (ManagementException) { }
            return null;
        }

        // saude do Windows: 0 boa, 1 aviso, 2 ruim, 5 desconhecida
        public static ItemSaude ItemDisco(string nome, bool hd, int saude, SaudeNvme n, int? desgaste, int errosNoWindows)
        {
            string valor = desgaste.HasValue ? Math.Min(100, desgaste.Value) + "% da vida útil usada" + (n != null && n.Graus > 0 && n.Graus < 130 ? ", " + n.Graus + " °C" : "") : hd ? "HD" : "Desgaste não informado";
            const string copie = "Faça uma cópia do que é importante agora e planeje trocar o disco.";
            ItemSaude r;
            // alertas do NVMe: 1 reserva acabando, 4 confiabilidade caindo, 8 so leitura; o 2 e so temperatura
            if (saude == 2 || (n != null && ((n.Alerta & 0x0D) != 0 || (n.Reserva <= 100 && n.Reserva < n.ReservaMinima))))
                r = Item(Nivel.Problema, valor, "O disco avisou que está falhando.", copie);
            else if (saude == 1) r = Item(Nivel.Problema, valor, "O Windows marcou este disco com aviso.", copie);
            else if (desgaste >= 90) r = Item(Nivel.Atencao, valor, "O SSD está no fim da vida que o fabricante prevê.", "Mantenha cópia do que é importante e planeje trocar.");
            else if (n != null && n.Erros > 0)
                r = Item(Nivel.Atencao, valor, "O SSD anotou " + Quantos(n.Erros > long.MaxValue ? long.MaxValue : (long)n.Erros, "erro de dados", "erros de dados") + " desde novo. " +
                    (errosNoWindows == 0 ? "O Windows não teve nenhum erro de disco em " + DiasHistorico + " dias, então pode ser só o jeito de contar deste modelo." : "O Windows também anotou " + Quantos(errosNoWindows, "erro", "erros") + " de disco em " + DiasHistorico + " dias."),
                    "Mantenha cópia do que é importante. Se o número subir de um dia para o outro, troque o disco.");
            else if (errosNoWindows > 0) r = Item(Nivel.Atencao, valor, "O Windows anotou " + Quantos(errosNoWindows, "erro", "erros") + " de disco em " + DiasHistorico + " dias.", "Confira o cabo do disco e mantenha cópia do que é importante.");
            else if (saude == 5 && n == null) r = Item(Nivel.SemLeitura, "Não deu para ler", "O Windows não informa a saúde deste disco.", null);
            else r = Item(Nivel.Bom, valor, "Sem avisos do disco nem do Windows." + (!hd && !desgaste.HasValue && !Sistema.EhAdmin ? " O desgaste aparece com o app aberto como administrador." : ""), null);
            r.Titulo = nome;
            return r;
        }

        static ItemSaude LeEspaco()
        {
            string sistema = Path.GetPathRoot(Environment.SystemDirectory);
            var l = new List<Tuple<string, long, long>>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
                try { if (d.DriveType == DriveType.Fixed && d.IsReady) l.Add(Tuple.Create(d.Name, d.TotalFreeSpace, d.TotalSize)); } catch (IOException) { }
            return l.Count == 0 ? SemLeitura("O Windows não listou os discos.") : ItemEspaco(l, sistema);
        }

        // {disco, livre, total}
        public static ItemSaude ItemEspaco(List<Tuple<string, long, long>> discos, string sistema)
        {
            const double gb = 1024.0 * 1024 * 1024;
            Func<Tuple<string, long, long>, Nivel> estado = d =>
            {
                double livre = d.Item2 / gb, parte = d.Item3 == 0 ? 0 : (double)d.Item2 / d.Item3;
                if (string.Equals(d.Item1, sistema, StringComparison.OrdinalIgnoreCase) && livre < 10) return Nivel.Problema;
                return parte < 0.10 && livre < 100 ? Nivel.Atencao : Nivel.Bom;
            };
            var ordem = discos.OrderBy(estado).ThenByDescending(d => string.Equals(d.Item1, sistema, StringComparison.OrdinalIgnoreCase)).ToList();
            Nivel pior = estado(ordem[0]);
            string valor = string.Join(" · ", ordem.Select(d => d.Item1.TrimEnd('\\') + " " + (d.Item2 / gb).ToString("0", Br) + " de " + (d.Item3 / gb).ToString("0", Br) + " GB livres"));
            if (pior == Nivel.Bom) return Item(pior, valor, "Tem folga para atualizações e para os jogos.", null);
            return Item(pior, valor, "Disco " + ordem[0].Item1.TrimEnd('\\') + " quase cheio. Com pouco espaço o SSD fica mais lento e as atualizações falham.", "Libere espaço na página Limpeza ou tire um jogo que não usa mais.");
        }

        public static ItemSaude ItemTrim(int? desligado)
        {
            if (desligado == 1) return Item(Nivel.Atencao, "Desligado", "Sem o TRIM, o SSD vai ficando mais lento para gravar.", "No Prompt de Comando como administrador: fsutil behavior set DisableDeleteNotify 0");
            return Item(Nivel.Bom, "Ligado", "O Windows avisa o SSD do que foi apagado, e ele mantém a velocidade.", null);
        }

        // ================= processador =================
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(string arquivo, IntPtr usuario, out IntPtr consulta);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(IntPtr consulta, string contador, IntPtr usuario, out IntPtr h);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr consulta);
        [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterArrayW(IntPtr h, uint formato, ref int tamanho, ref int itens, IntPtr dado);
        [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr consulta);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr raiz, ref Guid esquema, ref Guid sub, ref Guid ajuste, out uint valor);
        [StructLayout(LayoutKind.Sequential)] struct SYSTEM_POWER_STATUS { public byte Tomada, Bateria, Parte, Economia; public int Segundos, SegundosCheia; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

        static readonly object travaBoost = new object();
        static double boost;        // o maior valor ja medido (0 = ainda nao mediu)

        static ItemSaude LeBoost(bool deNovo, Func<bool> quedaRecente)
        {
            SYSTEM_POWER_STATUS energia;
            if (GetSystemPowerStatus(out energia) && energia.Tomada == 0) return Item(Nivel.SemLeitura, "Na bateria", "Na bateria o processador segura o clock de propósito.", "Ligue o notebook na tomada e clique em Ler de novo.");
            double maior;
            lock (travaBoost)
            {
                if (boost <= 0 || deNovo)
                {
                    if (Dpc.JogoOuMedicao() == null) boost = MedeDesempenho();
                    else if (boost <= 0) return Item(Nivel.SemLeitura, "Não medido", "Esta leitura ocupa um núcleo por um segundo, então espera o jogo ou a medição terminar.", "Feche o jogo e clique em Ler de novo.");
                }
                maior = boost;
            }
            int mhz = 0;
            foreach (ManagementObject o in Wmi(@"\\.\root\cimv2", "SELECT MaxClockSpeed FROM Win32_Processor")) mhz = Convert.ToInt32(o["MaxClockSpeed"] ?? 0);
            Guid plano = Energia.Ativo();
            return ItemBoost(maior, mhz, LePlano(plano, "be337238-0d82-4146-a960-4f3749d470c7"), LePlano(plano, "bc5038f7-23e0-4960-96da-33abaf5935ec"), LePlano(plano, "75b0ae3f-bce0-45a7-8c89-c9611c25e100"), quedaRecente());
        }

        // Ajuste do grupo "Gerenciamento de energia do processador", na tomada
        static int? LePlano(Guid plano, string ajuste)
        {
            Guid sub = new Guid("54533251-82be-4824-96c1-47b60b740d00"), a = new Guid(ajuste);
            uint v;
            return PowerReadACValueIndex(IntPtr.Zero, ref plano, ref sub, ref a, out v) == 0 ? (int)v : (int?)null;
        }

        // Um nucleo em carga por 1 s; devolve o maior "% Processor Performance" (100 = clock basico, acima = boost). 0 = sem leitura.
        static double MedeDesempenho()
        {
            IntPtr q, h;
            if (PdhOpenQueryW(null, IntPtr.Zero, out q) != 0) return 0;
            bool para = false;
            var carga = new Thread(() => { long x = 0; while (!Volatile.Read(ref para)) for (int i = 0; i < 100000; i++) x += i; GC.KeepAlive(x); });
            carga.IsBackground = true;
            double maior = 0;
            try
            {
                if (PdhAddEnglishCounterW(q, @"\Processor Information(*)\% Processor Performance", IntPtr.Zero, out h) != 0 || PdhCollectQueryData(q) != 0) return 0;
                carga.Start();
                for (int i = 0; i < 5; i++)
                {
                    Thread.Sleep(220);
                    // a primeira amostra ainda pega o processador saindo do repouso
                    if (PdhCollectQueryData(q) == 0 && i > 0) maior = Math.Max(maior, MaiorNucleo(h));
                }
            }
            finally
            {
                Volatile.Write(ref para, true);
                if (carga.IsAlive) carga.Join();
                PdhCloseQuery(q);
            }
            return maior;
        }

        static double MaiorNucleo(IntPtr contador)
        {
            const uint formato = 0x200 | 0x8000;        // PDH_FMT_DOUBLE | PDH_FMT_NOCAP100: sem ele o Windows corta em 100
            int tamanho = 0, itens = 0;
            PdhGetFormattedCounterArrayW(contador, formato, ref tamanho, ref itens, IntPtr.Zero);
            if (tamanho <= 0) return 0;
            IntPtr p = Marshal.AllocHGlobal(tamanho);
            try
            {
                double maior = 0;
                if (PdhGetFormattedCounterArrayW(contador, formato, ref tamanho, ref itens, p) != 0) return 0;
                // PDH_FMT_COUNTERVALUE_ITEM (x64, 24 bytes): nome, situacao (0 ou 1 = vale) e valor
                for (int i = 0; i < itens; i++)
                    if ((uint)Marshal.ReadInt32(p, i * 24 + 8) <= 1 && !Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, i * 24)).Contains("_Total"))
                        maior = Math.Max(maior, BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p, i * 24 + 16)));
                return maior;
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        // maior: % do clock basico. modo: PERFBOOSTMODE (0 = desligado); maximo: PROCTHROTTLEMAX em %; freqMax: PROCFREQMAX em MHz (0 = livre)
        public static ItemSaude ItemBoost(double maior, int mhz, int? modo, int? maximo, int? freqMax, bool quedaRecente)
        {
            if (maior <= 0) return SemLeitura("O Windows não informou o desempenho do processador.");
            Func<double, string> ghz = m => (m / 1000).ToString("0.00", Br) + " GHz";
            if (maior > 102)
                return Item(Nivel.Bom, mhz > 0 ? "Chegou a " + ghz(mhz * maior / 100) : "Funcionando", "Com um núcleo em carga, o processador passa do clock básico" + (mhz > 0 ? " (" + ghz(mhz) + ")" : "") + ".", null);
            string valor = "Parece sem boost" + (mhz > 0 ? ", parado em " + ghz(mhz * maior / 100) : ""), inicio = "Com um núcleo em carga, o clock não passou do básico. ";
            string plano = modo == 0 ? "O plano de energia do Windows está com o boost desligado." :
                           maximo.HasValue && maximo < 100 ? "O plano de energia do Windows limita o processador a " + maximo + "%." :
                           freqMax.HasValue && freqMax > 0 ? "O plano de energia do Windows limita o processador a " + freqMax + " MHz." : null;
            if (plano != null)
                return Item(Nivel.Atencao, valor, inicio + plano, "Em Painel de Controle > Opções de Energia, abra as configurações avançadas do plano e clique em Restaurar padrões do plano." +
                    (quedaRecente ? " Se o limite foi posto por causa das quedas, descubra a causa delas primeiro." : ""));
            return Item(Nivel.Atencao, valor, inicio + "No Windows está liberado. Se o seu processador tem boost, a trava deve vir da BIOS: multiplicador fixo em vez de Auto, ou o boost desligado." +
                (quedaRecente ? " Um clock fixado à mão também pode fazer parte da causa das quedas, mas daqui não dá para afirmar." : ""),
                (quedaRecente ? "Descubra antes por que o PC está caindo, ou mude só isto na BIOS e observe por uns dias: CPU Ratio em Auto e Core Performance Boost (AMD) ou Turbo Boost (Intel) ligado."
                              : "Na BIOS, deixe o CPU Ratio em Auto e o Core Performance Boost (AMD) ou Turbo Boost (Intel) ligado.") + " É o padrão de fábrica, não overclock, mas aumenta o consumo e o calor.");
        }

        // ================= memoria =================
        static ItemSaude LeCanais()
        {
            var bancos = new List<string[]>();
            bool soldada = false;
            foreach (ManagementObject o in Wmi(@"\\.\root\cimv2", "SELECT DeviceLocator, BankLabel, SMBIOSMemoryType FROM Win32_PhysicalMemory"))
            {
                int tipo = Convert.ToInt32(o["SMBIOSMemoryType"] ?? 0);
                if ((tipo >= 27 && tipo <= 30) || tipo == 35) soldada = true;       // LPDDR
                bancos.Add(new[] { o["DeviceLocator"] as string, o["BankLabel"] as string });
            }
            int encaixes = 0;
            foreach (ManagementObject o in Wmi(@"\\.\root\cimv2", "SELECT MemoryDevices FROM Win32_PhysicalMemoryArray")) encaixes += Convert.ToInt32(o["MemoryDevices"] ?? 0);
            return ItemCanais(bancos, encaixes, soldada);
        }

        // Letra do canal: DIMM_A1, ChannelA-DIMM0, "P0 CHANNEL A", A2...
        public static string Canal(string encaixe, string banco)
        {
            foreach (string s in new[] { encaixe, banco })
            {
                Match m = Regex.Match(s ?? "", @"CHANNEL[ _\-]*([A-H])(?![A-Z])|DIMM[ _\-]*([A-H])[ _\-]*\d?(?![A-Z0-9])|(?:^|[ _\-])([A-H])[1-4]$", RegexOptions.IgnoreCase);
                if (m.Success) return (m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value).ToUpperInvariant();
            }
            return null;
        }

        // bancos: {DeviceLocator, BankLabel} de cada modulo
        public static ItemSaude ItemCanais(List<string[]> bancos, int encaixes, bool soldada)
        {
            if (bancos.Count == 0) return SemLeitura("O Windows não informou os módulos de memória.");
            if (soldada) return Item(Nivel.SemLeitura, "Memória soldada", "Neste PC a memória vem na placa, e o Windows não informa os canais.", null);
            var letras = bancos.Select(b => Canal(b[0], b[1])).ToList();
            string modulos = Quantos(bancos.Count, "módulo", "módulos");
            if (bancos.Count == 1)
                return Item(Nivel.Atencao, "Um canal (1 módulo)", "Com um módulo só, o processador conversa com a memória pela metade da largura. Em jogos que pesam no processador, o FPS cai.", "Coloque outro módulo igual, no encaixe que o manual da placa-mãe indica.");
            if (letras.Any(x => x == null)) return Item(Nivel.SemLeitura, modulos, "A placa-mãe não informa em qual canal cada módulo está.", "Confira no manual se eles estão nos encaixes indicados para dois canais.");
            int canais = letras.Distinct().Count();
            if (canais == 1) return Item(Nivel.Problema, "Um canal (" + modulos + ")", "Os módulos estão no mesmo canal, e a memória trabalha pela metade da largura.", "Com o PC desligado, mude um módulo para o encaixe que o manual da placa-mãe indica para dois canais.");
            var onde = bancos.Select(b => Regex.Match(b[0] ?? "", @"([A-H])[ _\-]?([1-4])$", RegexOptions.IgnoreCase)).ToList();
            bool primeiros = bancos.Count == 2 && encaixes == 4 && onde.All(m => m.Success && m.Groups[2].Value == "1");
            return Item(Nivel.Bom, (canais == 2 ? "Dois canais" : canais + " canais") + " (" + modulos + ")", "A memória usa a largura toda." +
                (primeiros ? " Os módulos estão em A1 e B1; muitas placas-mãe com quatro encaixes pedem A2 e B2 para dois módulos. Confira no manual da sua." : ""), null);
        }

        public static ItemSaude ItemVelocidade(int atual, int anunciada, bool quedaRecente)
        {
            if (atual <= 0) return SemLeitura("O Windows não informou a velocidade da memória.");
            string valor = atual + " MT/s" + (anunciada > atual ? " de " + anunciada : "");
            if (atual >= anunciada * 0.98) return Item(Nivel.Bom, valor, "Roda na velocidade que o módulo anuncia.", null);
            if (quedaRecente)
                return Item(Nivel.Atencao, valor, "Está abaixo do que o módulo anuncia. Como o PC desligou sozinho há pouco tempo, isso fica para depois: velocidade maior é overclock e pode piorar.", "Deixe como está até o PC passar um mês sem cair.");
            return Item(Nivel.Atencao, valor, "Está abaixo do que o módulo anuncia. Subir ajuda o FPS nos jogos que pesam no processador.", "Se o PC estiver estável, ligue o perfil D.O.C.P., EXPO ou XMP na BIOS e rode o teste de memória da página Início.");
        }

        // ================= video =================
        static ItemSaude LeDriver(InfoGpu g)
        {
            if (g == null) return SemLeitura("O Windows não encontrou a placa de vídeo.");
            DateTime? data = null;
            foreach (ManagementObject o in Wmi(@"\\.\root\cimv2", "SELECT PNPDeviceID, DriverDate FROM Win32_VideoController"))
                if (string.Equals(o["PNPDeviceID"] as string, g.PnpId, StringComparison.OrdinalIgnoreCase)) data = DataWmi(o["DriverDate"] as string);
            const string classe = @"SYSTEM\CurrentControlSet\Control\Class\";
            string chave = Registro.LeTexto(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Enum\" + g.PnpId, "Driver");
            string adrenalin = chave == null ? null : Registro.LeTexto(Raiz.HKLM, classe + chave, "RadeonSoftwareVersion");
            return ItemDriver(VersaoDriver(g.Fabricante, g.Driver, adrenalin), data, DateTime.Now, g.Fabricante);
        }

        // "20261210000000.000000-000": a data vem em UTC a meia-noite; converter para a hora local daria um dia antes
        public static DateTime? DataWmi(string v)
        {
            DateTime d;
            return v != null && v.Length >= 8 && DateTime.TryParseExact(v.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : (DateTime?)null;
        }

        // O numero que a pessoa conhece: Adrenalin 26.12.1 ou 560.94, em vez de 32.0.15.6094
        public static string VersaoDriver(string fabricante, string driver, string adrenalin)
        {
            if (driver == null) return null;
            if (fabricante == "AMD" && !string.IsNullOrWhiteSpace(adrenalin)) return "Adrenalin " + adrenalin.Trim() + " (" + driver + ")";
            string n = driver.Replace(".", "");
            return fabricante == "NVIDIA" && n.Length >= 5 ? n.Substring(n.Length - 5, 3) + "." + n.Substring(n.Length - 2) + " (" + driver + ")" : driver;
        }

        public static ItemSaude ItemDriver(string versao, DateTime? data, DateTime agora, string fabricante)
        {
            if (versao == null) return SemLeitura("O Windows não informou o driver da placa de vídeo.");
            if (data == null) return Item(Nivel.SemLeitura, versao, "O Windows não informou a data deste driver.", null);
            int meses = (int)((agora - data.Value).TotalDays / 30.4);
            string valor = versao + ", de " + data.Value.ToString("dd/MM/yyyy");
            if (meses < 12) return Item(Nivel.Bom, valor, meses < 1 ? "Driver com menos de um mês." : "Driver de " + Quantos(meses, "mês", "meses") + " atrás. Não precisa trocar se os jogos estão bem.", null);
            return Item(Nivel.Atencao, valor, "Driver com mais de um ano. Jogos novos podem rodar pior ou nem abrir.", "Baixe o atual no site da " + (fabricante == "Outra" ? "fabricante da placa" : fabricante) + ".");
        }

        // ---- PCIe pelo gerenciador de dispositivos (cfgmgr32) ----
        [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY { public Guid fmtid; public int pid; }
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out int no, string id, int opcoes);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Parent(out int pai, int no, int opcoes);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_IDW(int no, StringBuilder id, int tamanho, int opcoes);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_PropertyW(int no, ref DEVPROPKEY chave, out int tipo, byte[] dado, ref int tamanho, int opcoes);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_First_Log_Conf(out IntPtr conf, int no, int opcoes);
        [DllImport("cfgmgr32.dll")] static extern int CM_Free_Log_Conf_Handle(IntPtr conf);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Next_Res_Des(out IntPtr recurso, IntPtr anterior, int tipo, out int achado, int opcoes);
        [DllImport("cfgmgr32.dll")] static extern int CM_Free_Res_Des_Handle(IntPtr recurso);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Res_Des_Data_Size(out int tamanho, IntPtr recurso, int opcoes);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Res_Des_Data(IntPtr recurso, byte[] dado, int tamanho, int opcoes);

        // DEVPKEY_PciDevice_*: 9 velocidade, 10 linhas, 11 velocidade maxima, 12 linhas maximas
        static int PropPci(int no, int pid)
        {
            var k = new DEVPROPKEY(); k.fmtid = new Guid("3AB22E31-8264-4B4E-9AF5-A8D2D8E33E62"); k.pid = pid;
            var b = new byte[16]; int n = b.Length, tipo;
            return CM_Get_DevNode_PropertyW(no, ref k, out tipo, b, ref n, 0) == 0 && n == 4 ? BitConverter.ToInt32(b, 0) : 0;
        }

        static ItemSaude LePcie(InfoGpu g)
        {
            if (g == null) return SemLeitura("O Windows não encontrou a placa de vídeo.");
            int no, pai;
            if (CM_Locate_DevNodeW(out no, g.PnpId, 0) != 0) return SemLeitura("O Windows não achou o encaixe da placa.");
            // As Radeon novas tem uma ponte dentro da placa: o que o Windows ve e a ligacao interna, sempre no maximo
            if (g.Fabricante == "AMD" && CM_Get_Parent(out pai, no, 0) == 0)
            {
                var id = new StringBuilder(400);
                CM_Get_Device_IDW(pai, id, id.Capacity, 0);
                if (Regex.IsMatch(id.ToString(), "VEN_1002&DEV_147[89]", RegexOptions.IgnoreCase)) return ItemPcieAmd(g.Nome, LinhasAmd());
            }
            return ItemPcie(PropPci(no, 9), PropPci(no, 10), PropPci(no, 11), PropPci(no, 12), Hardware.TemBateria());
        }

        public static ItemSaude ItemPcie(int vel, int linhas, int maxVel, int maxLinhas, bool notebook)
        {
            if (vel <= 0 || linhas <= 0 || maxLinhas <= 0) return SemLeitura("O Windows não informou a ligação desta placa.");
            string valor = "PCIe " + vel + ".0 x" + linhas, max = "PCIe " + Math.Max(vel, maxVel) + ".0 x" + maxLinhas;
            string repouso = vel < maxVel ? " A velocidade cai em repouso para economizar energia e sobe no jogo; placa-mãe mais antiga também limita. Para conferir, volte aqui com um jogo aberto." : "";
            if (linhas >= maxLinhas) return Item(Nivel.Bom, valor, "A placa usa todas as linhas." + repouso, null);
            if (notebook && linhas >= 4) return Item(Nivel.Bom, valor, "A placa aceita " + max + ", mas em notebook é normal vir com menos linhas." + repouso, null);
            return Item(Nivel.Atencao, valor, "A placa aceita até " + max + " e está com menos linhas. " + (linhas >= 8 ? "Com 8 linhas a perda de FPS costuma ser pequena." : "Com " + linhas + " a perda de FPS pode ser grande."),
                "Com o PC desligado, confira se a placa está no primeiro encaixe e bem presa. Em algumas placas-mãe, um segundo SSD M.2 divide as linhas: veja no manual.");
        }

        // Linhas do encaixe pela DLL do driver da AMD (ADL, sensor BUS_LANES). A velocidade tambem vem, mas sem unidade documentada.
        delegate IntPtr Aloca(int tamanho);
        [DllImport("atiadlxx.dll")] static extern int ADL2_Main_Control_Create(Aloca f, int soConectadas, ref IntPtr ctx);
        [DllImport("atiadlxx.dll")] static extern int ADL2_Main_Control_Destroy(IntPtr ctx);
        [DllImport("atiadlxx.dll")] static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr ctx, ref int total);
        [DllImport("atiadlxx.dll")] static extern int ADL2_New_QueryPMLogData_Get(IntPtr ctx, int id, IntPtr sensores);
        const int BusLanes = 41;

        static int LinhasAmd()
        {
            IntPtr ctx = IntPtr.Zero, p = IntPtr.Zero;
            Aloca aloca = n => Marshal.AllocCoTaskMem(n);
            try
            {
                if (ADL2_Main_Control_Create(aloca, 1, ref ctx) != 0) return 0;
                int total = 0, tam = 4 + 256 * 8;
                ADL2_Adapter_NumberOfAdapters_Get(ctx, ref total);
                p = Marshal.AllocCoTaskMem(tam);
                for (int id = 0; id < total; id++)
                {
                    Marshal.Copy(new byte[tam], 0, p, tam);
                    // ADLPMLogDataOutput: tamanho e 256 pares {existe, valor}
                    if (ADL2_New_QueryPMLogData_Get(ctx, id, p) == 0 && Marshal.ReadInt32(p, 4 + BusLanes * 8) != 0) return Marshal.ReadInt32(p, 8 + BusLanes * 8);
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            finally
            {
                if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p);
                if (ctx != IntPtr.Zero) ADL2_Main_Control_Destroy(ctx);
                GC.KeepAlive(aloca);
            }
            return 0;
        }

        // Placas AMD que ja saem de fabrica com menos de 16 linhas
        static int MaximoAmd(string nome)
        {
            if (Regex.IsMatch(nome, @"RX (6400|6500)")) return 4;
            return Regex.IsMatch(nome, @"RX (5500|6600|6650|7600)") ? 8 : 16;
        }

        public static ItemSaude ItemPcieAmd(string nome, int linhas)
        {
            if (linhas != 1 && linhas != 2 && linhas != 4 && linhas != 8 && linhas != 16) return SemLeitura("Nesta placa o Windows só vê a ligação interna, e o driver da AMD não informou a do encaixe.");
            int max = MaximoAmd(nome);
            if (linhas >= max) return Item(Nivel.Bom, "PCIe x" + linhas, "É o máximo desta placa. A geração do PCIe em uso não deu para confirmar: o Windows só vê a ligação interna da placa.", null);
            return Item(Nivel.Atencao, "PCIe x" + linhas + " de x" + max, linhas >= 8 ? "A perda de FPS com 8 linhas costuma ser pequena." : "Com " + linhas + " linhas a perda de FPS pode ser grande.",
                "Com o PC desligado, confira se a placa está no primeiro encaixe e bem presa. Em algumas placas-mãe, um segundo SSD M.2 divide as linhas: veja no manual.");
        }

        // ---- Resizable BAR: o tamanho da janela de memoria que a placa abre para o processador ----
        // Sem ele a janela fica nos 256 MB classicos; com ele cobre a memoria toda da placa.
        static long MaiorBar(string pnp)
        {
            int no; IntPtr conf;
            if (CM_Locate_DevNodeW(out no, pnp, 0) != 0 || CM_Get_First_Log_Conf(out conf, no, 2 /* ALLOC_LOG_CONF */) != 0) return 0;
            long maior = 0;
            foreach (int tipo in new[] { 1 /* ResType_Mem */, 7 /* ResType_MemLarge */ })
            {
                IntPtr de = conf, r; int achado, n;
                while (CM_Get_Next_Res_Des(out r, de, tipo, out achado, 0) == 0)
                {
                    if (de != conf) CM_Free_Res_Des_Handle(de);
                    de = r;
                    if (CM_Get_Res_Des_Data_Size(out n, r, 0) != 0 || n < 24) continue;
                    var b = new byte[n];
                    // MEM_DES e MEM_LARGE_DES comecam iguais: quantidade, tipo, inicio (8) e fim (16)
                    if (CM_Get_Res_Des_Data(r, b, n, 0) == 0) maior = Math.Max(maior, BitConverter.ToInt64(b, 16) - BitConverter.ToInt64(b, 8) + 1);
                }
                if (de != conf) CM_Free_Res_Des_Handle(de);
            }
            CM_Free_Log_Conf_Handle(conf);
            return maior;
        }

        public static ItemSaude ItemRebar(string nome, long bar, long memoriaMB, bool quedaRecente)
        {
            const long mb = 1024 * 1024;
            bool serve = Regex.IsMatch(nome, @"RX (6[4-9]|7[5-9]|9[0-9])\d\d|RTX [3-9]0[5-9]0|Arc.*[AB]\d{3}", RegexOptions.IgnoreCase);
            if (memoriaMB < 1024 || (!serve && bar <= 256 * mb)) return null;      // integrada, ou placa que nao oferece
            const string como = "O Windows não informa direto: isto vem do tamanho da janela de memória que a placa abre para o processador, ";
            if (bar <= 0) return SemLeitura("O Windows não informou a janela de memória da placa.");
            string janela = bar >= 1024 * mb ? (bar / mb / 1024) + " GB" : (bar / mb) + " MB", total = Math.Round(memoriaMB / 1024.0) + " GB";
            if (bar >= memoriaMB * mb * 9 / 10) return Item(Nivel.Bom, "Parece ligado", como + "e ela cobre os " + total + " da placa.", null);
            if (bar > 256 * mb) return Item(Nivel.SemLeitura, "Não deu para saber", como + "e ela tem " + janela + " de " + total + ", nem o padrão nem a memória toda.", null);
            return Item(Nivel.Atencao, "Parece desligado", como + "e ela está em " + janela + ", com " + total + " na placa. Ligado, alguns jogos ganham FPS e outros ficam iguais.",
                "Na BIOS, ligue Above 4G Decoding e Re-Size BAR Support." + (quedaRecente ? " Não é overclock, mas espere descobrir por que o PC está caindo: mude uma coisa de cada vez." : ""));
        }

        // ---- monitor ----
        public static ItemSaude ItemHz(int atual, int maximo)
        {
            if (atual <= 1) return SemLeitura("O Windows não informou a frequência do monitor.");
            if (maximo - atual <= 1) return Item(Nivel.Bom, atual + " Hz", "É o máximo que o monitor aceita nesta resolução.", null);
            return Item(Nivel.Atencao, atual + " Hz de " + maximo, "O monitor aceita mais e o Windows está usando menos. O jogo fica menos fluido.", "Em Configurações > Sistema > Tela > Exibição avançada, escolha " + maximo + " Hz.");
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string dispositivo, uint indice, ref DISPLAY_DEVICE dd, uint opcoes);

        // So faz sentido com duas placas; em notebook a tela fica mesmo na integrada
        static ItemSaude LeSaida()
        {
            if (Hardware.Gpus().Count < 2 || Hardware.TemBateria()) return null;
            var telas = new List<KeyValuePair<string, bool>>();
            for (uint i = 0; ; i++)
            {
                var dd = new DISPLAY_DEVICE(); dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & 1) != 0) telas.Add(new KeyValuePair<string, bool>(VenDev(dd.DeviceID), (dd.StateFlags & 4) != 0));     // em uso / principal
            }
            return ItemSaida(telas, Integradas());
        }

        static string VenDev(string id)
        {
            Match m = Regex.Match(id ?? "", @"VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase);
            return m.Success ? (m.Groups[1].Value + ":" + m.Groups[2].Value).ToUpperInvariant() : "";
        }

        // telas: {placa, principal}; integradas: {placa, e integrada}
        public static ItemSaude ItemSaida(List<KeyValuePair<string, bool>> telas, Dictionary<string, bool> integradas)
        {
            if (!integradas.Values.Contains(true) || !integradas.Values.Contains(false)) return null;
            if (telas.Count == 0 || telas.Any(t => !integradas.ContainsKey(t.Key))) return SemLeitura("O Windows não informou em qual placa cada tela está.");
            var erradas = telas.Where(t => integradas[t.Key]).ToList();
            if (erradas.Count == 0) return Item(Nivel.Bom, "Na placa de vídeo", "O monitor está na placa dedicada, como deve ser.", null);
            bool principal = erradas.Any(t => t.Value);
            return Item(principal ? Nivel.Problema : Nivel.Atencao, principal ? "Na placa-mãe" : "Segunda tela na placa-mãe",
                principal ? "O monitor está na saída da placa-mãe, que usa o vídeo do processador. A placa de vídeo dedicada fica de lado ou trabalha dobrado." : "A tela principal está certa. A outra usa o vídeo do processador, o que pode atrapalhar um pouco.",
                "Passe o cabo para uma saída da placa de vídeo, mais embaixo na traseira do gabinete.");
        }

        // O proprio driver diz se a placa e integrada (DXCore, Windows 10 2004 ou mais novo)
        [ComImport, Guid("78ee5945-c36e-4b13-a669-005dd11c0f06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXCoreAdapterFactory { [PreserveSig] int CreateAdapterList(uint n, [In, MarshalAs(UnmanagedType.LPArray)] Guid[] filtros, ref Guid riid, out IDXCoreAdapterList lista); }
        [ComImport, Guid("526c7776-40e9-459b-b711-f32ad76dfc28"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXCoreAdapterList { [PreserveSig] int GetAdapter(uint i, ref Guid riid, out IDXCoreAdapter placa); [PreserveSig] uint GetAdapterCount(); }
        [ComImport, Guid("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXCoreAdapter
        {
            [PreserveSig] byte IsValid();
            [PreserveSig] byte IsAttributeSupported(ref Guid atributo);
            [PreserveSig] byte IsPropertySupported(uint propriedade);
            [PreserveSig] int GetProperty(uint propriedade, IntPtr tamanho, [Out, MarshalAs(UnmanagedType.LPArray)] byte[] dado);
        }
        [DllImport("dxcore.dll")] static extern int DXCoreCreateAdapterFactory(ref Guid riid, out IDXCoreAdapterFactory fabrica);

        // {placa: e integrada}. Vazio se o Windows nao tem a DXCore.
        public static Dictionary<string, bool> Integradas()
        {
            var d = new Dictionary<string, bool>();
            try
            {
                Guid gf = typeof(IDXCoreAdapterFactory).GUID, gl = typeof(IDXCoreAdapterList).GUID, ga = typeof(IDXCoreAdapter).GUID;
                IDXCoreAdapterFactory f; IDXCoreAdapterList l;
                if (DXCoreCreateAdapterFactory(ref gf, out f) != 0) return d;
                var d3d11 = new[] { new Guid("8c47866b-7583-450d-f0f0-6bada895af4b") };     // DXCORE_ADAPTER_ATTRIBUTE_D3D11_GRAPHICS
                if (f.CreateAdapterList(1, d3d11, ref gl, out l) != 0) return d;
                for (uint i = 0; i < l.GetAdapterCount(); i++)
                {
                    IDXCoreAdapter a;
                    byte[] real = new byte[1], integrada = new byte[1], id = new byte[20];
                    if (l.GetAdapter(i, ref ga, out a) != 0 || a.GetProperty(11, (IntPtr)1, real) != 0 || real[0] == 0) continue;       // IsHardware
                    if (a.IsPropertySupported(12) == 0 || a.GetProperty(12, (IntPtr)1, integrada) != 0 || a.GetProperty(14, (IntPtr)20, id) != 0) continue;     // IsIntegrated, HardwareIDParts
                    d[BitConverter.ToUInt32(id, 0).ToString("X4") + ":" + BitConverter.ToUInt32(id, 4).ToString("X4")] = integrada[0] != 0;
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            return d;
        }

        // ================= rede =================
        [DllImport("iphlpapi.dll")] static extern int GetBestInterface(uint destino, out int indice);

        static ItemSaude LeRede()
        {
            // So consulta a tabela de rotas do Windows: nada sai do PC
            int indice;
            if (GetBestInterface(0x01010101, out indice) != 0) return Item(Nivel.SemLeitura, "Sem internet", "O PC não está ligado em nenhuma rede.", null);
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                IPv4InterfaceProperties p = null;
                try { p = n.GetIPProperties().GetIPv4Properties(); } catch (NetworkInformationException) { }
                if (p != null && p.Index == indice) return ItemRede(n.NetworkInterfaceType, n.Speed);
            }
            return SemLeitura("O Windows não informou qual placa de rede está em uso.");
        }

        public static ItemSaude ItemRede(NetworkInterfaceType tipo, long bps)
        {
            string vel = bps <= 0 ? "" : bps >= 1000000000 ? (bps / 1e9).ToString("0.#", Br) + " Gbps" : (bps / 1000000) + " Mbps";
            if (tipo == NetworkInterfaceType.Wireless80211)
                return Item(Nivel.Atencao, "Wi-Fi" + (vel == "" ? "" : ", " + vel), "O Wi-Fi varia mais que o cabo. No jogo online isso vira pico de ping e perda de pacote.", "Se der, ligue o PC no roteador com cabo. Se não der, use a rede de 5 GHz ou 6 GHz.");
            if (tipo != NetworkInterfaceType.Ethernet && tipo != NetworkInterfaceType.GigabitEthernet) return Item(Nivel.SemLeitura, "Não deu para saber", "A internet passa por uma VPN ou placa virtual.", null);
            if (vel == "") return SemLeitura("O Windows não informou a velocidade do cabo.");
            if (bps <= 100000000)
                return Item(Nivel.Atencao, "Cabo, " + vel, "O cabo está ligado a " + vel + ". Quase toda placa atual chega a 1 Gbps. O ping não muda, mas os downloads ficam lentos.", "Troque o cabo por um Cat 5e ou melhor e teste outra porta do roteador.");
            return Item(Nivel.Bom, "Cabo, " + vel, "Ligação por cabo, a mais estável para jogar.", null);
        }

        // ================= tempo ligado =================
        static bool ReinicioPendente()
        {
            return Registro.ChaveExiste(Raiz.HKLM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending") ||
                   Registro.ChaveExiste(Raiz.HKLM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        }

        public static ItemSaude ItemLigado(TimeSpan ligado, bool pendente, bool inicioRapido)
        {
            string valor = ligado.TotalDays >= 2 ? (int)ligado.TotalDays + " dias" : ligado.TotalHours >= 1 ? Quantos((int)ligado.TotalHours, "hora", "horas") : Quantos((int)ligado.TotalMinutes, "minuto", "minutos");
            string rapido = inicioRapido ? " A Inicialização Rápida está ligada: Desligar não zera este tempo, só Reiniciar." : "";
            if (pendente) return Item(Nivel.Atencao, valor + ", reinício pendente", "Uma atualização do Windows espera o PC reiniciar. Até lá ela pode trabalhar em segundo plano." + rapido, "Reinicie o PC antes de jogar.");
            if (ligado.TotalDays >= 14) return Item(Nivel.Atencao, valor, "Faz tempo que o Windows não reinicia. Programas e drivers vão acumulando memória." + rapido, "Reinicie o PC quando puder.");
            return Item(Nivel.Bom, valor, "Nenhuma atualização esperando reinício." + rapido, null);
        }
    }
}
