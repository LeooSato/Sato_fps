using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Sato_fps
{
    public static partial class Testes
    {
        // ---- eventos de exemplo, no formato do Visualizador de Eventos ----
        static string Evento(string fonte, int id, int nivel, DateTime local, string dados)
        {
            return "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='" + fonte + "'/><EventID Qualifiers='0'>" + id + "</EventID><Level>" + nivel +
                   "</Level><TimeCreated SystemTime='" + local.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffffff") + "Z'/></System><EventData>" + dados + "</EventData></Event>";
        }

        static string Evento41(DateTime quando, long codigo, DateTime? botao, string longo, int suspensao)
        {
            return Evento("Microsoft-Windows-Kernel-Power", 41, 1, quando,
                "<Data Name='BugcheckCode'>" + codigo + "</Data><Data Name='BugcheckParameter1'>0x0</Data><Data Name='SleepInProgress'>" + suspensao + "</Data><Data Name='PowerButtonTimestamp'>" +
                (botao.HasValue ? botao.Value.ToFileTimeUtc() : 0) + "</Data><Data Name='LongPowerButtonPressDetected'>" + longo + "</Data>");
        }

        // 6008: a hora vai em dois SYSTEMTIME (local e UTC), em hexadecimal
        static string Evento6008(DateTime quando, DateTime vivo)
        {
            Func<DateTime, string> st = d => string.Concat(new[] { d.Year, d.Month, (int)d.DayOfWeek, d.Day, d.Hour, d.Minute, d.Second, 0 }.Select(n => (n & 255).ToString("X2") + (n >> 8).ToString("X2")));
            return Evento("EventLog", 6008, 2, quando, "<Data>x</Data><Binary>" + st(vivo) + st(vivo.ToUniversalTime()) + "0000</Binary>");
        }

        static EventoPc Ev(string xml) { return Saude.DeXml(xml, "amduw23g-1"); }

        [Teste("saude: tipos de queda")]
        static void TesteQuedas()
        {
            var d = new DateTime(2026, 12, 15, 9, 14, 11, DateTimeKind.Local);
            Queda azul = Ev(Evento41(d, 159, null, "false", 0)).Queda;
            Confere(azul.Tipo == TipoQueda.TelaAzul && azul.Codigo == 0x9F && Saude.TituloQueda(azul) == "Tela azul 0x9F", "tela azul: codigo vem em decimal");
            Confere(Saude.ContaQueda(azul).Contains("suspender"), "tela azul: explica o codigo conhecido");
            Confere(Ev(Evento41(d, 159, d.AddMinutes(-5), "true", 0)).Queda.Tipo == TipoQueda.TelaAzul, "tela azul e botao: vale a tela azul");
            Queda botao = Ev(Evento41(d, 0, d.AddMinutes(-20), "false", 4)).Queda;
            Confere(botao.Tipo == TipoQueda.Botao && botao.Botao == d.AddMinutes(-20) && botao.Quando == d.AddMinutes(-20), "botao: a hora do aperto e a da queda");
            Confere(!Saude.ContaQueda(botao).Contains("suspens"), "botao: nao culpa a suspensao, que o proprio aperto inicia");
            Confere(Ev(Evento41(d, 0, null, "true", 0)).Queda.Tipo == TipoQueda.Botao, "botao: so o aviso de aperto longo ja basta");
            Queda nada = Ev(Evento41(d, 0, null, "false", 0)).Queda;
            Confere(nada.Tipo == TipoQueda.SemRegistro && nada.Voltou == d && nada.Quando == d, "tudo zero: sem registro");
            Confere(Ev(Evento("Microsoft-Windows-Kernel-Power", 41, 1, d, "")).Queda.Tipo == TipoQueda.SemRegistro, "evento 41 sem dados: sem registro, sem erro");
            Confere(Ev(Evento("Microsoft-Windows-Kernel-Power", 42, 4, d, "")) == null, "outro evento da mesma fonte: ignora");

            Confere(Ev(Evento6008(d, d.AddHours(-9))).Vivo == d.AddHours(-9), "6008: le a ultima hora em que o PC estava vivo");
            Confere(Ev(Evento("EventLog", 6008, 2, d, "<Binary>zz</Binary>")).Vivo == null, "6008 estragado: sem hora");
            Confere(Ev(Evento("Display", 4101, 3, d, "")).Tipo == "video" && Ev(Evento("amduw23g-1", 9, 2, d, "")).Tipo == "video", "erro de video: 4101 e o driver desta placa");
            Confere(Ev(Evento("nvlddmkm", 14, 3, d, "")) == null, "aviso comum do driver de video nao conta");
            Confere(Ev(Evento("Microsoft-Windows-WHEA-Logger", 18, 2, d, "")).Grave && !Ev(Evento("Microsoft-Windows-WHEA-Logger", 17, 3, d, "")).Grave && Ev(Evento("Microsoft-Windows-WHEA-Logger", 1, 4, d, "")) == null, "WHEA: grave, corrigido e informativo");
        }

        [Teste("saude: junta a queda com o que houve em volta")]
        static void TesteLinhaDoTempo()
        {
            var d = new DateTime(2026, 12, 15, 9, 14, 11, DateTimeKind.Local);
            var ev = new[] {
                Evento("Microsoft-Windows-Kernel-General", 12, 4, d.AddDays(-3), ""),
                Evento("Microsoft-Windows-Power-Troubleshooter", 1, 4, d.AddMinutes(-11), ""),
                Evento("Display", 4101, 3, d.AddMinutes(-15), ""),
                Evento("Microsoft-Windows-WHEA-Logger", 18, 2, d.AddDays(-2), ""),
                Evento("Microsoft-Windows-Kernel-General", 12, 4, d.AddSeconds(-10), ""),
                Evento41(d, 0, null, "false", 0),
                Evento6008(d.AddSeconds(15), d.AddHours(-9)),
            }.Select(Ev).ToList();
            var l = Saude.MontaQuedas(ev);
            Confere(l.Count == 1 && l[0].Ligou == d.AddDays(-3), "acha quando o PC tinha ligado antes, nao o boot da volta");
            Confere(l[0].Sinal == d.AddMinutes(-11) && l[0].DepoisDeAcordar, "acordou depois da hora do 6008: vale a mais nova");
            Confere(l[0].Perto.Count == 1 && l[0].Perto[0].Contains("vídeo"), "junta o erro de video de perto e deixa o WHEA de dois dias antes");
            Confere(Saude.ContaQueda(l[0]).Contains("Parou entre 09:03") && Saude.ContaQueda(l[0]).Contains("suspensão"), "conta a queda: " + Saude.ContaQueda(l[0]));

            ev.Add(Ev(Evento("Microsoft-Windows-WER-SystemErrorReporting", 1001, 2, d.AddMinutes(1), "<Data Name='param1'>0x00000116 (0x0, 0x0)</Data>")));
            l = Saude.MontaQuedas(ev);
            Confere(l[0].Tipo == TipoQueda.TelaAzul && l[0].Codigo == 0x116, "41 zerado com evento de tela azul depois de ligar: tela azul");
            Confere(Saude.MontaQuedas(new List<EventoPc>()).Count == 0, "sem eventos: nenhuma queda");

            var agora = d.AddDays(1);
            Func<int, TipoQueda, Queda> q = (dias, tipo) => { var x = new Queda(); x.Voltou = agora.AddDays(-dias); x.Tipo = tipo; return x; };
            Confere(Saude.ItemQuedas(new List<Queda>(), agora, false).Estado == Nivel.Bom, "nenhuma queda: bom");
            Confere(Saude.ItemQuedas(new List<Queda> { q(45, TipoQueda.SemRegistro) }, agora, false).Estado == Nivel.Bom, "so queda antiga: bom, com o historico");
            ItemSaude i = Saude.ItemQuedas(new List<Queda> { q(1, TipoQueda.Botao), q(2, TipoQueda.SemRegistro), q(45, TipoQueda.SemRegistro) }, agora, true);
            Confere(i.Estado == Nivel.Atencao && i.Valor.StartsWith("2 quedas") && i.Texto.Contains("Em 90 dias foram 3") && i.Texto.Contains("não separam") && i.Texto.Contains("registro de tela azul está desligado"), "duas quedas: atencao, sem chutar a causa");
            Confere(Saude.ItemQuedas(Enumerable.Range(1, 3).Select(n => q(n, TipoQueda.SemRegistro)).ToList(), agora, false).Estado == Nivel.Problema, "tres sem registro no mes: problema");
        }

        [Teste("saude: relatorios do driver de video")]
        static void TesteRelatoriosVideo()
        {
            Func<string, string> r = arq => Evento("Windows Error Reporting", 1001, 4, DateTime.Now, "<Data Name='EventName'>LiveKernelEvent</Data><Data Name='AttachedFiles'>\n\\\\?\\C:\\WINDOWS\\LiveKernelReports\\" + arq + "\n\\\\?\\C:\\WINDOWS\\TEMP\\WER-1.xml</Data>");
            var l = Saude.RelatoriosVideo(new[] { r(@"AMD_WATCHDOG\AMD_WATCHDOG-20261211-0115.dmp"), r(@"AMD_WATCHDOG\AMD_WATCHDOG-20261211-0115.dmp"), r(@"WATCHDOG\WATCHDOG-20260907-1727.dmp"), r(@"WATCHDOG4400-20260907-1727.dmp"), r(@"USBHUB3\USBHUB3-20261201-1000.dmp") });
            Confere(l.Count == 2 && l[0] == new DateTime(2026, 12, 11, 1, 15, 0) && l[1] == new DateTime(2026, 9, 7, 17, 27, 0), "relatorio repetido conta uma vez, e o de USB fica fora (" + l.Count + ")");
            var agora = new DateTime(2026, 12, 15);
            var junto = new List<EventoPc> { new EventoPc("video", l[0].AddSeconds(20)), new EventoPc("whea", l[0]) };
            ItemSaude i = Saude.ItemFalhasVideo(junto, l.Take(1).ToList(), agora);
            Confere(i.Estado == Nivel.Atencao && i.Valor == "1 falha em 90 dias", "evento e relatorio do mesmo momento sao uma falha: " + i.Valor);
            Confere(Saude.ItemFalhasVideo(new List<EventoPc>(), l, agora).Valor == "1 falha em 90 dias", "relatorio de mais de 90 dias fica fora");
            Confere(Saude.ItemFalhasVideo(new List<EventoPc>(), new List<DateTime>(), agora).Estado == Nivel.Bom, "sem falha: bom");
        }

        [Teste("saude: boost do processador")]
        static void TesteBoost()
        {
            ItemSaude i = Saude.ItemBoost(100.2, 3600, 2, 100, 0, false);
            Confere(i.Estado == Nivel.Atencao && i.Valor == "Parece sem boost, parado em 3,61 GHz" && i.Texto.Contains("deve vir da BIOS") && i.Texto.Contains("Se o seu processador tem boost") && i.Fazer.Contains("Auto"), "100% com o Windows liberado: suspeita da BIOS");
            Confere(!i.Texto.Contains("quedas") && i.Fazer.Contains("não overclock") && i.Fazer.Contains("calor"), "sem queda: ensina a voltar ao padrao e avisa do calor");
            i = Saude.ItemBoost(100, 3600, 2, 100, 0, true);
            Confere(i.Estado == Nivel.Atencao && i.Fazer.StartsWith("Descubra antes") && i.Texto.Contains("não dá para afirmar"), "com queda recente: a causa das quedas vem primeiro, sem culpar o clock");
            i = Saude.ItemBoost(100, 3600, 0, 100, 0, false);
            Confere(i.Estado == Nivel.Atencao && i.Texto.Contains("boost desligado") && !i.Texto.Contains("BIOS") && i.Fazer.Contains("Opções de Energia"), "boost desligado no plano: a causa e o Windows");
            Confere(Saude.ItemBoost(99, 3600, 2, 99, 0, false).Texto.Contains("limita o processador a 99%") && Saude.ItemBoost(83, 3600, 2, 100, 3000, false).Texto.Contains("3000 MHz"), "estado maximo ou frequencia limitada no plano");
            i = Saude.ItemBoost(125, 3600, 2, 100, 0, true);
            Confere(i.Estado == Nivel.Bom && i.Valor == "Chegou a 4,50 GHz" && i.Fazer == null, "125%: bom, com o clock atingido (" + i.Valor + ")");
            Confere(Saude.ItemBoost(102, 3600, 2, 100, 0, false).Estado == Nivel.Atencao && Saude.ItemBoost(102.1, 3600, 2, 100, 0, false).Estado == Nivel.Bom, "o limite e 102%");
            Confere(Saude.ItemBoost(0, 3600, 2, 100, 0, false).Estado == Nivel.SemLeitura, "contador sem valor: nao deu para ler");
            Confere(Saude.ItemBoost(100, 0, null, null, null, false).Valor == "Parece sem boost" && Saude.ItemBoost(130, 0, null, null, null, false).Estado == Nivel.Bom, "sem o clock basico nem o plano: mostra so o que sabe");
        }

        [Teste("saude: memoria")]
        static void TesteMemoriaCanais()
        {
            Func<string[], int, ItemSaude> c = (pares, encaixes) => Saude.ItemCanais(pares.Select(p => p.Split('|')).ToList(), encaixes, false);
            Confere(Saude.Canal("DIMM_A1", "BANK 0") == "A" && Saude.Canal("ChannelB-DIMM0", null) == "B" && Saude.Canal("DIMM 0", "P0 CHANNEL A") == "A" && Saude.Canal("Controller0-DIMM_B2", "") == "B", "acha o canal nos nomes mais comuns");
            Confere(Saude.Canal("DIMM 0", "BANK 0") == null, "sem letra: nao inventa canal");
            ItemSaude i = c(new[] { "DIMM_A1|BANK 0", "DIMM_B1|BANK 2" }, 4);
            Confere(i.Estado == Nivel.Bom && i.Valor.StartsWith("Dois canais") && i.Texto.Contains("A2 e B2"), "dois canais em A1 e B1: bom, com a dica do manual");
            Confere(!c(new[] { "DIMM_A2|BANK 1", "DIMM_B2|BANK 3" }, 4).Texto.Contains("A2 e B2"), "A2 e B2: sem dica");
            Confere(c(new[] { "DIMM_A1|BANK 0", "DIMM_A2|BANK 1" }, 4).Estado == Nivel.Problema, "dois modulos no mesmo canal: problema");
            Confere(c(new[] { "DIMM_A2|BANK 1" }, 4).Estado == Nivel.Atencao, "um modulo: um canal");
            Confere(c(new[] { "DIMM 0|BANK 0", "DIMM 1|BANK 1" }, 2).Estado == Nivel.SemLeitura, "placa que nao diz o canal: nao deu para ler");
            Confere(Saude.ItemCanais(new List<string[]> { new[] { "A", "" } }, 2, true).Estado == Nivel.SemLeitura, "memoria soldada: nao deu para ler");

            Confere(Saude.ItemVelocidade(3200, 3200, true).Estado == Nivel.Bom && Saude.ItemVelocidade(2666, 0, false).Estado == Nivel.Bom, "velocidade anunciada, ou sem anuncio para comparar: bom");
            i = Saude.ItemVelocidade(3000, 3200, true);
            Confere(i.Estado == Nivel.Atencao && !(i.Texto + i.Fazer).Contains("D.O.C.P") && !(i.Texto + i.Fazer).Contains("XMP"), "com queda recente: nao manda ligar o perfil");
            Confere(Saude.ItemVelocidade(2133, 3200, false).Fazer.Contains("XMP"), "sem queda: ensina o perfil");
            Confere(Saude.ItemVelocidade(0, 3200, false).Estado == Nivel.SemLeitura, "velocidade zero: nao deu para ler");
        }

        [Teste("saude: video, monitor e rede")]
        static void TesteVideoMonitor()
        {
            ItemSaude i = Saude.ItemPcie(1, 16, 4, 16, false);
            Confere(i.Estado == Nivel.Bom && i.Texto.Contains("repouso"), "PCIe em repouso (1.0 x16 de 4.0): nao e alarme");
            Confere(Saude.ItemPcie(4, 8, 4, 16, false).Estado == Nivel.Atencao && Saude.ItemPcie(1, 4, 4, 16, false).Texto.Contains("grande"), "menos linhas do que a placa aceita: atencao");
            Confere(Saude.ItemPcie(4, 8, 4, 16, true).Estado == Nivel.Bom, "notebook com 8 linhas: normal");
            Confere(Saude.ItemPcie(0, 0, 0, 0, false).Estado == Nivel.SemLeitura, "sem dado do PCIe: nao deu para ler");
            Confere(Saude.ItemPcieAmd("AMD Radeon RX 6600", 8).Estado == Nivel.Bom && Saude.ItemPcieAmd("AMD Radeon RX 6500 XT", 4).Estado == Nivel.Bom, "RX 6600 sai de fabrica com 8 linhas, e a 6500 com 4");
            Confere(Saude.ItemPcieAmd("AMD Radeon RX 6800 XT", 8).Estado == Nivel.Atencao && Saude.ItemPcieAmd("AMD Radeon RX 6600", 0).Estado == Nivel.SemLeitura, "RX 6800 com 8: atencao; sem sensor: nao deu para ler");

            const long mb = 1024 * 1024;
            Confere(Saude.ItemRebar("AMD Radeon RX 6600", 256 * mb, 8176, true).Valor == "Parece desligado", "janela de 256 MB: parece desligado");
            Confere(Saude.ItemRebar("NVIDIA GeForce RTX 3060", 12288 * mb, 12288, false).Valor == "Parece ligado", "janela do tamanho da placa: parece ligado");
            Confere(Saude.ItemRebar("AMD Radeon RX 6600", 2048 * mb, 8176, false).Estado == Nivel.SemLeitura, "janela no meio do caminho: nao deu para saber");
            Confere(Saude.ItemRebar("NVIDIA GeForce GTX 1060", 256 * mb, 6144, false) == null, "placa que nao oferece: nao mostra");

            Confere(Saude.DataWmi("20261210000000.000000-000") == new DateTime(2026, 12, 10) && Saude.DataWmi("x") == null, "data do driver sem o fuso tirar um dia");
            Confere(Saude.VersaoDriver("NVIDIA", "32.0.15.6094", null).StartsWith("560.94") && Saude.VersaoDriver("AMD", "32.0.21045.35002", "26.12.1").StartsWith("Adrenalin 26.12.1"), "versao do jeito que o fabricante escreve");
            var agora = new DateTime(2026, 12, 23);
            Confere(Saude.ItemDriver("1", agora.AddMonths(-3), agora, "AMD").Estado == Nivel.Bom && Saude.ItemDriver("1", agora.AddMonths(-20), agora, "AMD").Estado == Nivel.Atencao, "driver velho: atencao so depois de um ano");

            Confere(Saude.ItemHz(320, 320).Estado == Nivel.Bom && Saude.ItemHz(143, 144).Estado == Nivel.Bom && Saude.ItemHz(60, 144).Estado == Nivel.Atencao, "frequencia do monitor");
            var placas = new Dictionary<string, bool> { { "1002:73FF", false }, { "1002:1638", true } };
            Func<string, bool, KeyValuePair<string, bool>> tela = (placa, principal) => new KeyValuePair<string, bool>(placa, principal);
            Confere(Saude.ItemSaida(new List<KeyValuePair<string, bool>> { tela("1002:1638", true) }, placas).Estado == Nivel.Problema, "monitor na saida da placa-mae: problema");
            Confere(Saude.ItemSaida(new List<KeyValuePair<string, bool>> { tela("1002:73FF", true), tela("1002:1638", false) }, placas).Estado == Nivel.Atencao, "so a segunda tela na placa-mae: atencao");
            Confere(Saude.ItemSaida(new List<KeyValuePair<string, bool>> { tela("1002:73FF", true) }, placas).Estado == Nivel.Bom, "monitor na placa de video: bom");
            Confere(Saude.ItemSaida(new List<KeyValuePair<string, bool>> { tela("1002:73FF", true) }, new Dictionary<string, bool> { { "1002:73FF", false } }) == null, "uma placa so: nao mostra");

            Confere(Saude.ItemRede(NetworkInterfaceType.Ethernet, 1000000000).Valor == "Cabo, 1 Gbps" && Saude.ItemRede(NetworkInterfaceType.Ethernet, 2500000000).Valor == "Cabo, 2,5 Gbps", "cabo rapido: bom");
            Confere(Saude.ItemRede(NetworkInterfaceType.Ethernet, 100000000).Estado == Nivel.Atencao, "cabo a 100 Mbps: atencao");
            Confere(Saude.ItemRede(NetworkInterfaceType.Wireless80211, 866000000).Estado == Nivel.Atencao && Saude.ItemRede(NetworkInterfaceType.Ppp, 0).Estado == Nivel.SemLeitura, "Wi-Fi e VPN");
        }

        [Teste("saude: disco e tempo ligado")]
        static void TesteDiscoSaude()
        {
            var b = new byte[560];
            BitConverter.GetBytes((ushort)(273 + 42)).CopyTo(b, 49); b[51] = 100; b[52] = 10; b[53] = 15;
            BitConverter.GetBytes(13905UL).CopyTo(b, 48 + 128);
            SaudeNvme n = Saude.LogNvme(b, 48);
            Confere(n.Graus == 42 && n.Gasto == 15 && n.Horas == 13905 && n.Erros == 0, "le a pagina de saude do NVMe");
            Confere(Saude.ItemDisco("SSD", false, 0, n, n.Gasto, 0).Estado == Nivel.Bom, "SSD saudavel");
            n.Erros = 12027;
            ItemSaude i = Saude.ItemDisco("SSD", false, 0, n, n.Gasto, 0);
            Confere(i.Estado == Nivel.Atencao && i.Texto.Contains("12.027") && i.Texto.Contains("pode ser só"), "erros no contador sem erro no Windows: atencao, sem alarme");
            n.Reserva = 223;
            Confere(Saude.ItemDisco("SSD", false, 0, n, n.Gasto, 0).Estado == Nivel.Atencao, "reserva fora da norma (223%): ignora");
            n.Reserva = 5;
            Confere(Saude.ItemDisco("SSD", false, 0, n, n.Gasto, 0).Estado == Nivel.Problema, "reserva abaixo do minimo: problema");
            n.Reserva = 100; n.Alerta = 2;
            Confere(Saude.ItemDisco("SSD", false, 0, n, n.Gasto, 0).Estado == Nivel.Atencao, "alerta so de temperatura nao e disco morrendo");
            Confere(Saude.ItemDisco("SSD", false, 0, null, 95, 0).Estado == Nivel.Atencao && Saude.ItemDisco("HD", true, 2, null, null, 0).Estado == Nivel.Problema, "SSD gasto e HD com falha");
            Confere(Saude.ItemDisco("HD", true, 0, null, null, 3).Estado == Nivel.Atencao, "erros de disco no Windows: atencao");

            const long gb = 1024L * 1024 * 1024;
            Func<long, long, string, ItemSaude> e = (livre, total, sistema) => Saude.ItemEspaco(new List<Tuple<string, long, long>> { Tuple.Create(@"C:\", livre * gb, total * gb) }, sistema);
            Confere(e(275, 930, @"C:\").Estado == Nivel.Bom && e(40, 930, @"C:\").Estado == Nivel.Atencao && e(6, 930, @"C:\").Estado == Nivel.Problema, "espaco livre");
            Confere(e(150, 4000, @"C:\").Estado == Nivel.Bom && e(6, 930, @"D:\").Estado == Nivel.Atencao, "disco grande com 150 GB livres esta bom; disco de jogos cheio nao e problema do Windows");
            Confere(Saude.ItemTrim(0).Estado == Nivel.Bom && Saude.ItemTrim(null).Estado == Nivel.Bom && Saude.ItemTrim(1).Estado == Nivel.Atencao, "TRIM");

            Confere(Saude.ItemLigado(TimeSpan.FromHours(3), false, false).Valor == "3 horas" && Saude.ItemLigado(TimeSpan.FromHours(3), true, false).Estado == Nivel.Atencao, "reinicio pendente");
            Confere(Saude.ItemLigado(TimeSpan.FromDays(20), false, true).Texto.Contains("Inicialização Rápida"), "muitos dias ligado com inicio rapido: explica que so Reiniciar zera");
        }

        [Teste("saude: um item com erro nao derruba os outros")]
        static void TesteItensIsolados()
        {
            var bom = new ItemSaude(); bom.Estado = Nivel.Bom; bom.Valor = "ok";
            using (var solta = new ManualResetEvent(false))
            {
                var l = Saude.EmParalelo(new[] {
                    Saude.Tarefa("a", "Quebra", "", () => { throw new InvalidOperationException("WMI fora do ar"); }),
                    Saude.Tarefa("b", "Bom", "", () => bom),
                    Saude.Tarefa("c", "Nao se aplica", "", () => null),
                    Saude.Tarefa("d", "Demora", "", () => { solta.WaitOne(20000); return null; }),
                }, 700);
                solta.Set();
                Confere(l.Count == 3 && l[0].Estado == Nivel.SemLeitura && l[0].Titulo == "Quebra" && l[0].Texto.Contains("WMI fora do ar"), "o que falha vira \"nao deu para ler\", com o motivo");
                Confere(l[1].Estado == Nivel.Bom && l[1].Valor == "ok" && l[1].Titulo == "Bom", "o que vem depois da falha aparece");
                Confere(l[2].Estado == Nivel.SemLeitura && l[2].Texto.Contains("demorou"), "o que trava nao segura a pagina");
            }
        }

        // ---- travadinhas: EVENT_RECORD montado byte a byte ----
        static IntPtr RegistroEtw(string provedor, byte opcode, long hora, byte[] dados)
        {
            IntPtr e = Marshal.AllocHGlobal(112 + dados.Length), d = new IntPtr(e.ToInt64() + 112);
            Marshal.Copy(new byte[112], 0, e, 112);
            Marshal.Copy(dados, 0, d, dados.Length);
            Marshal.WriteInt64(e, 16, hora);
            Marshal.Copy(new Guid(provedor).ToByteArray(), 0, new IntPtr(e.ToInt64() + 24), 16);
            Marshal.WriteByte(e, 45, opcode);
            Marshal.WriteInt16(e, 86, (short)dados.Length);
            Marshal.WriteIntPtr(e, 96, d);
            return e;
        }

        const string PerfInfoGuid = "ce1dbfb4-137e-4da6-87b0-3f59aa102cbc", ImageGuid = "2cb15d1d-5fc1-11d2-abe1-00a0c911f518";
        const long Freq = 10000000;     // 10 MHz, o relogio de quase todo Windows 10 e 11

        static EventoDpc? LeDpc(string provedor, byte opcode, long inicio, long fim, ulong rotina, int tamanho)
        {
            var dados = new byte[tamanho];
            BitConverter.GetBytes(inicio).CopyTo(dados, 0);
            if (tamanho >= 16) BitConverter.GetBytes(rotina).CopyTo(dados, 8);
            IntPtr e = RegistroEtw(provedor, opcode, fim, dados);
            EventoDpc ev;
            try { return Dpc.LeEvento(e, Freq, out ev) ? ev : (EventoDpc?)null; }
            finally { Marshal.FreeHGlobal(e); }
        }

        [Teste("travadinhas: leitura dos eventos")]
        static void TesteDpcBytes()
        {
            const ulong rotina = 0xFFFFF80312345678;
            EventoDpc? ev = LeDpc(PerfInfoGuid, 68, 5000000, 5001500, rotina, 16);
            Confere(ev.HasValue && !ev.Value.Isr && ev.Value.Rotina == rotina && Math.Abs(ev.Value.Us - 150) < 0.001, "DPC de 150 us");
            ev = LeDpc(PerfInfoGuid, 67, 100, 300, rotina, 20);
            Confere(ev.HasValue && ev.Value.Isr && Math.Abs(ev.Value.Us - 20) < 0.001, "ISR de 20 us");
            Confere(new byte[] { 66, 69, 70 }.All(op => { var x = LeDpc(PerfInfoGuid, op, 1, 2, rotina, 16); return x.HasValue && !x.Value.Isr; }), "os outros tipos de DPC");
            Confere(new byte[] { 50, 95 }.All(op => { var x = LeDpc(PerfInfoGuid, op, 1, 2, rotina, 24); return x.HasValue && x.Value.Isr; }), "os outros tipos de ISR (MSI e aninhada)");
            Confere(LeDpc(PerfInfoGuid, 46, 1, 2, rotina, 16) == null && LeDpc(ImageGuid, 68, 1, 2, rotina, 16) == null, "outro evento ou outro provedor: ignora");
            Confere(LeDpc(PerfInfoGuid, 68, 1, 2, rotina, 8) == null, "evento curto demais: ignora, sem ler memoria alheia");
            Confere(LeDpc(PerfInfoGuid, 68, 500, 100, rotina, 16) == null && LeDpc(PerfInfoGuid, 68, 0, Freq * 60, rotina, 16) == null, "relogio para tras ou um minuto: ignora");

            Func<byte, ulong, string, ModuloKernel> img = (op, inicio, nome) =>
            {
                var d = new byte[56].Concat(Encoding.Unicode.GetBytes(nome + "\0")).ToArray();
                BitConverter.GetBytes(inicio).CopyTo(d, 0); BitConverter.GetBytes(0x10000UL).CopyTo(d, 8);
                IntPtr e = RegistroEtw(ImageGuid, op, 1, d);
                try { return Dpc.LeModulo(e); } finally { Marshal.FreeHGlobal(e); }
            };
            ModuloKernel m = img(3, 0xFFFFF80312340000, @"\SystemRoot\System32\drivers\ndis.sys");
            Confere(m != null && m.Inicio == 0xFFFFF80312340000 && m.Tamanho == 0x10000 && m.Caminho.EndsWith("ndis.sys"), "driver ja carregado");
            Confere(img(3, 0x7FF600000000, @"\Windows\System32\user32.dll") == null && img(2, 0xFFFFF80312340000, "x.sys") == null, "DLL de programa e driver que saiu: ignora");
            string w = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            Confere(Dpc.CaminhoReal(@"\SystemRoot\System32\a.sys") == w + @"\System32\a.sys" && Dpc.CaminhoReal(@"\Device\HarddiskVolume3\Windows\System32\a.sys") == w + @"\System32\a.sys", "caminho do driver");
        }

        [Teste("travadinhas: conta por driver")]
        static void TesteDpcConta()
        {
            Func<ulong, ulong, string, ModuloKernel> mod = (inicio, tam, nome) => { var m = new ModuloKernel(); m.Inicio = inicio; m.Tamanho = tam; m.Caminho = @"\SystemRoot\System32\drivers\" + nome; return m; };
            const ulong k = 0xFFFFF80000000000;
            var mods = new[] { mod(k + 0x300000, 0x50000, "naoexiste.sys"), mod(k + 0x100000, 0x10000, "ndis.sys"), mod(k + 0x200000, 0x80000, "nvlddmkm.sys") };
            var ordem = mods.OrderBy(m => m.Inicio).ToList();
            Confere(Dpc.Acha(ordem, k + 0x100000) == mods[1] && Dpc.Acha(ordem, k + 0x27FFFF) == mods[2] && Dpc.Acha(ordem, k + 0x280000) == null && Dpc.Acha(ordem, k) == null, "endereco dentro, no fim, no buraco e antes de todos");

            Action<Dpc.Soma, bool, ulong, double, int> poe = (s, isr, rotina, us, vezes) => { var e = new EventoDpc(); e.Isr = isr; e.Rotina = rotina; e.Us = us; for (int i = 0; i < vezes; i++) s.Junta(e); };
            var soma = new Dpc.Soma();
            poe(soma, false, k + 0x100010, 20, 1000); poe(soma, false, k + 0x200010, 120, 10); poe(soma, false, k + 0x200020, 60, 10); poe(soma, true, k + 0x200030, 30, 5); poe(soma, false, k + 0x900000, 5, 1);
            ResultadoDpc r = Dpc.Calcula(soma, mods, 30, 16, 0);
            Confere(r.Vezes == 1026 && r.Drivers.Count == 3 && r.Drivers[0].Arquivo == "nvlddmkm.sys" && r.Drivers[0].Vezes == 25, "junta as rotinas do mesmo driver e poe o pior primeiro");
            Confere(r.Longas == 15 && r.PiorDpcUs == 120 && r.PiorIsrUs == 30 && !r.Drivers[0].PiorFoiIsr, "acima do recomendado: 100 us em DPC e 25 us em ISR (" + r.Longas + ")");
            Confere(Math.Abs(r.ParteCpu - (20000 + 1200 + 600 + 150 + 5) / (30e6 * 16) * 100) < 1e-9, "parte do processador");
            Confere(r.Estado == Nivel.Bom && r.Fazer == null && r.Drivers.Any(d => d.Arquivo == "" && d.Nome.Contains("não identificado")), "nada acima de 1 ms: bom, e o endereco desconhecido aparece como tal");

            poe(soma, false, k + 0x300010, 1400, 1);
            r = Dpc.Calcula(soma, mods, 30, 16, 0);
            Confere(r.Estado == Nivel.Bom && r.Titulo == "Um pico isolado" && r.Drivers[0].Nome == "naoexiste.sys" && r.Texto.Contains("1,40 ms"), "um pico: avisa que nao e defeito");
            poe(soma, false, k + 0x200010, 1000, 4);
            r = Dpc.Calcula(soma, mods, 30, 16, 12);
            Confere(r.Estado == Nivel.Atencao && r.MuitoLongas == 5 && r.Fazer.Contains("Repita") && r.Texto.Contains("perdeu 12"), "pausas repetidas: atencao, e conta os eventos perdidos");
            Confere(Dpc.Calcula(new Dpc.Soma(), mods, 30, 16, -1).Estado == Nivel.SemLeitura, "nenhum evento: nao diz que esta bom");
            Confere(Medicao.Dica(98, false).Contains("overclock") && !Medicao.Dica(98, true).Contains("overclock") && Medicao.Dica(null, true) == null, "PC com queda sem explicacao: nao sugere overclock");
        }
    }
}
