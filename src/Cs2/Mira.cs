using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Sato_fps
{
    // A mira do CS2 depois de setembro de 2026: tamanhos em pixels, na altura de tela em que ela foi feita.
    // O formato dos codigos esta documentado em https://github.com/akiver/csgo-sharecode (doc/code_layout.md).
    public class Mira
    {
        public int Estilo = 4, Contorno, Espessura = 1, Espaco, Tamanho = 4, LimiteAbertura = 181, Divisao = 3, Altura = 1080;
        public int R, G = 255, B, A = 255, ContornoR, ContornoG, ContornoB, ContornoA = 255;
        public bool SegueCoice, Ponto, T, LunetaComCor;
        public double AlfaDentro = 1, AlfaFora = 0.35, ProporcaoDivisao, EscalaLuneta = 1;
        public int? Precisao;           // espessura da mira dos rifles de precisao: o codigo nao leva

        public static readonly string[] Estilos = { "Cruz dinâmica", "Círculo dinâmico", "Cruz dinâmica (clássica)", "Círculo estático", "Cruz estática",
            "Cruz dinâmica (antiga)", "Apenas ponto", "Quadrante dinâmico", "Quadrado estático", "Quadrante estático" };

        // Abre quando a pessoa anda ou atira
        public bool Dinamica { get { return Estilo == 0 || Estilo == 1 || Estilo == 2 || Estilo == 5 || Estilo == 7; } }

        // Sem I, g, l, 0 e 1
        const string Letras = "ABCDEFGHJKLMNOPQRSTUVWXYZabcdefhijkmnopqrstuvwxyz23456789";
        static readonly Regex Novo = new Regex("^CS([" + Letras + "]{44})$");
        static readonly Regex Antigo = new Regex("^CSGO((?:-?[" + Letras + "]{5}){5})$");

        public static bool PareceCodigo(string s)
        {
            return s != null && (s.StartsWith("CSGO-", StringComparison.OrdinalIgnoreCase) || (s.StartsWith("CS", StringComparison.Ordinal) && s.Length >= 30 && s.IndexOf(' ') < 0));
        }

        // Numero na base 57, a primeira letra vale menos; os bytes saem do maior para o menor
        static byte[] DaBase57(string s, int tamanho)
        {
            var b = new byte[tamanho];
            for (int i = s.Length - 1; i >= 0; i--)
            {
                int resto = Letras.IndexOf(s[i]);
                for (int k = tamanho - 1; k >= 0; k--) { int v = b[k] * 57 + resto; b[k] = (byte)v; resto = v >> 8; }
                if (resto != 0) throw new FormatException("este código não é válido");
            }
            return b;
        }

        static string ParaBase57(byte[] bytes, int letras)
        {
            var b = (byte[])bytes.Clone();
            var s = new char[letras];
            for (int i = 0; i < letras; i++)
            {
                int resto = 0;
                for (int k = 0; k < b.Length; k++) { int v = resto * 256 + b[k]; b[k] = (byte)(v / 57); resto = v % 57; }
                s[i] = Letras[resto];
            }
            return new string(s);
        }

        static byte Soma(byte[] b) { int s = 0; for (int i = 1; i < b.Length; i++) s += b[i]; return (byte)s; }

        static double Casas(double v) { return Math.Round(v, 2); }

        // Lanca FormatException com o motivo, pronto para mostrar
        public static Mira DoCodigo(string codigo)
        {
            codigo = (codigo ?? "").Trim();
            var m = new Mira();
            Match novo = Novo.Match(codigo), antigo = Antigo.Match(codigo);
            if (novo.Success)
            {
                byte[] b = DaBase57(novo.Groups[1].Value, 32);
                if (b[0] != Soma(b)) throw new FormatException("este código não confere: veja se ele foi copiado inteiro");
                if (b[1] != 1) throw new FormatException("este código é de uma versão mais nova do CS2 que o app ainda não conhece");
                m.Altura = b[2] | b[3] << 8;
                m.Estilo = b[4] & 31; m.SegueCoice = (b[4] & 32) != 0; m.Ponto = (b[4] & 64) != 0; m.T = (b[4] & 128) != 0;
                m.R = b[5]; m.G = b[6]; m.B = b[7]; m.A = b[8];
                m.ContornoR = b[9]; m.ContornoG = b[10]; m.ContornoB = b[11]; m.ContornoA = b[12];
                m.Espessura = b[13] & 63; m.Contorno = b[13] >> 6;
                m.Espaco = (short)(b[14] | b[15] << 8);
                m.Tamanho = b[16]; m.LimiteAbertura = b[17];
                uint c = BitConverter.ToUInt32(b, 18);
                m.Divisao = (int)(c & 127);
                m.AlfaDentro = Casas((c >> 7 & 127) / 100.0);
                m.AlfaFora = Casas((c >> 14 & 127) / 100.0 + 0.3);
                m.ProporcaoDivisao = Casas((c >> 21 & 127) / 100.0);
                m.LunetaComCor = (c >> 28 & 1) != 0;
                m.EscalaLuneta = Casas(Math.Min(2, (b[22] + 10) / 100.0));
            }
            else if (antigo.Success)
            {
                byte[] b = DaBase57(antigo.Groups[1].Value.Replace("-", ""), 18);
                if (b[0] != Soma(b)) throw new FormatException("este código não confere: veja se ele foi copiado inteiro");
                if (b[1] < 3) throw new FormatException("este código é de antes de setembro de 2026. O CS2 passou a medir a mira em pixels e não aceita mais esse formato");
                if (b[1] > 4) throw new FormatException("não conheço esta versão de código de mira");
                m.Estilo = b[2] & 15; m.SegueCoice = (b[2] & 16) != 0; m.Ponto = (b[2] & 64) != 0; m.T = (b[2] & 128) != 0;
                m.R = b[3]; m.G = b[4]; m.B = b[5]; m.A = b[6];
                m.Espaco = b[7]; m.Tamanho = b[8]; m.LimiteAbertura = b[9];
                uint c = BitConverter.ToUInt32(b, 10);
                m.Divisao = (int)(c & 127);
                m.AlfaDentro = Casas((c >> 7 & 31) * 0.05);
                m.AlfaFora = Casas((c >> 12 & 15) * 0.05 + 0.3);
                m.ProporcaoDivisao = Casas((c >> 16 & 127) / 100.0);
                m.Espessura = (int)(c >> 23 & 31);
                m.Contorno = b[1] == 3 ? (b[2] >> 5 & 1) : (int)(c >> 28 & 3);
                m.Altura = b[14] | b[15] << 8;
            }
            else throw new FormatException("este código não está completo. O novo começa com CS e tem 46 letras e números");
            string erro = m.Problema();
            if (erro != null) throw new FormatException("este código não é válido: " + erro);
            return m;
        }

        // O que o jogo nao aceitaria; null se esta tudo dentro das faixas dele
        public string Problema()
        {
            if (Estilo < 0 || Estilo > 9) return "estilo " + Estilo;
            if (Contorno < 0 || Contorno > 2) return "contorno " + Contorno;
            if (Espessura < 0 || Espessura > 32) return "espessura " + Espessura;
            if (Tamanho < 0 || Tamanho > 255) return "tamanho " + Tamanho;
            if (Espaco < -3840 || Espaco > 3840) return "espaçamento " + Espaco;
            if (Altura < 200 || Altura > 8640) return "altura de tela " + Altura;
            if (LimiteAbertura < 0 || LimiteAbertura > 255 || Divisao < 0 || Divisao > 127) return "abertura";
            foreach (int c in new[] { R, G, B, A, ContornoR, ContornoG, ContornoB, ContornoA }) if (c < 0 || c > 255) return "cor";
            if (AlfaDentro < 0 || AlfaDentro > 1 || AlfaFora < 0.3 || AlfaFora > 1 || ProporcaoDivisao < 0 || ProporcaoDivisao > 1) return "transparência";
            if (EscalaLuneta < 0.1 || EscalaLuneta > 2) return "ponto da luneta";
            if (Precisao.HasValue && (Precisao < 0 || Precisao > 32)) return "mira de precisão";
            return null;
        }

        // Codigo que o CS2 de hoje importa em Configuracoes > Mira
        public string Codigo()
        {
            var b = new byte[32];
            b[1] = 1;
            b[2] = (byte)Altura; b[3] = (byte)(Altura >> 8);
            b[4] = (byte)(Estilo & 31 | (SegueCoice ? 32 : 0) | (Ponto ? 64 : 0) | (T ? 128 : 0));
            b[5] = (byte)R; b[6] = (byte)G; b[7] = (byte)B; b[8] = (byte)A;
            b[9] = (byte)ContornoR; b[10] = (byte)ContornoG; b[11] = (byte)ContornoB; b[12] = (byte)ContornoA;
            b[13] = (byte)(Espessura & 63 | Contorno << 6);
            b[14] = (byte)Espaco; b[15] = (byte)(Espaco >> 8);
            b[16] = (byte)Tamanho; b[17] = (byte)LimiteAbertura;
            uint c = (uint)Divisao & 127 | Cem(AlfaDentro) << 7 | Cem(AlfaFora - 0.3) << 14 | Cem(ProporcaoDivisao) << 21 | (LunetaComCor ? 1u << 28 : 0);
            BitConverter.GetBytes(c).CopyTo(b, 18);
            b[22] = (byte)(Cem(EscalaLuneta) - 10);
            b[0] = Soma(b);
            return "CS" + ParaBase57(b, 44);
        }

        static uint Cem(double v) { return (uint)Math.Max(0, Math.Round(v * 100)); }

        static string N(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
        static string S(bool v) { return v ? "1" : "0"; }

        // Nome no arquivo do jogo e valor (sim/nao como 1/0: quem grava usa o jeito que ja esta no arquivo)
        public List<KeyValuePair<string, string>> Campos()
        {
            var l = new List<KeyValuePair<string, string>>();
            Action<string, string> p = (k, v) => l.Add(new KeyValuePair<string, string>(k, v));
            p("cl_crosshairstyle", N(Estilo)); p("cl_crosshair_length", N(Tamanho)); p("cl_crosshair_thickness", N(Espessura)); p("cl_crosshair_gap", N(Espaco));
            p("cl_crosshaircolor_r", N(R)); p("cl_crosshaircolor_g", N(G)); p("cl_crosshaircolor_b", N(B)); p("cl_crosshaircolor_a", N(A));
            p("cl_crosshair_drawoutline", N(Contorno));
            p("cl_crosshairoutline_r", N(ContornoR)); p("cl_crosshairoutline_g", N(ContornoG)); p("cl_crosshairoutline_b", N(ContornoB)); p("cl_crosshairoutline_a", N(ContornoA));
            p("cl_crosshairdot", S(Ponto)); p("cl_crosshair_t", S(T)); p("cl_crosshair_recoil", S(SegueCoice));
            p("cl_crosshair_dynamic_spread_limit", N(LimiteAbertura)); p("cl_crosshair_dynamic_splitdist", N(Divisao));
            p("cl_crosshair_dynamic_splitalpha_innermod", N(AlfaDentro)); p("cl_crosshair_dynamic_splitalpha_outermod", N(AlfaFora));
            p("cl_crosshair_dynamic_maxdist_splitratio", N(ProporcaoDivisao));
            p("cl_ironsight_usecrosshaircolor", S(LunetaComCor)); p("cl_ironsight_dot_scale", N(EscalaLuneta));
            p("cl_crosshair_screen_height", N(Altura));
            if (Precisao.HasValue) p("cl_crosshair_sniper_width", N(Precisao.Value));
            return l;
        }

        // De nome-valor (arquivo do jogo ou pagina do pro). null se falta o basico ou se algo nao e numero.
        public static Mira DosCampos(Func<string, string> le)
        {
            var m = new Mira();
            bool ruim = false;
            Func<string, bool, double, double> num = (k, precisa, padrao) =>
            {
                string s = le(k); double v;
                if (s == null) { if (precisa) ruim = true; return padrao; }
                if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return 1;
                if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return 0;
                if (!double.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) || Math.Abs(v) > 100000) { ruim = true; return padrao; }
                return v;
            };
            // tamanho quebrado e mira da escala antiga: nao serve
            Func<string, bool, int, int> inteiro = (k, precisa, padrao) => { double v = num(k, precisa, padrao); if (v != Math.Floor(v)) ruim = true; return (int)v; };
            m.Estilo = inteiro("cl_crosshairstyle", true, 4);
            m.Tamanho = inteiro("cl_crosshair_length", true, 4); m.Espessura = inteiro("cl_crosshair_thickness", true, 1); m.Espaco = inteiro("cl_crosshair_gap", true, 0);
            m.R = inteiro("cl_crosshaircolor_r", true, 0); m.G = inteiro("cl_crosshaircolor_g", true, 255); m.B = inteiro("cl_crosshaircolor_b", true, 0); m.A = inteiro("cl_crosshaircolor_a", false, 255);
            m.Altura = inteiro("cl_crosshair_screen_height", true, 1080);
            m.Contorno = inteiro("cl_crosshair_drawoutline", false, 0);
            m.ContornoR = inteiro("cl_crosshairoutline_r", false, 0); m.ContornoG = inteiro("cl_crosshairoutline_g", false, 0);
            m.ContornoB = inteiro("cl_crosshairoutline_b", false, 0); m.ContornoA = inteiro("cl_crosshairoutline_a", false, 255);
            m.Ponto = num("cl_crosshairdot", false, 0) != 0; m.T = num("cl_crosshair_t", false, 0) != 0; m.SegueCoice = num("cl_crosshair_recoil", false, 0) != 0;
            m.LimiteAbertura = inteiro("cl_crosshair_dynamic_spread_limit", false, 181); m.Divisao = inteiro("cl_crosshair_dynamic_splitdist", false, 3);
            m.AlfaDentro = num("cl_crosshair_dynamic_splitalpha_innermod", false, 1); m.AlfaFora = num("cl_crosshair_dynamic_splitalpha_outermod", false, 0.35);
            m.ProporcaoDivisao = num("cl_crosshair_dynamic_maxdist_splitratio", false, 0);
            m.LunetaComCor = num("cl_ironsight_usecrosshaircolor", false, 0) != 0; m.EscalaLuneta = num("cl_ironsight_dot_scale", false, 1);
            if (le("cl_crosshair_sniper_width") != null) m.Precisao = inteiro("cl_crosshair_sniper_width", false, 1);
            return ruim || m.Problema() != null ? null : m;
        }
    }
}
