using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace Sato_fps
{
    // O que a pessoa colou: link do ProSettings, nome do pro ou codigo de mira
    public class PedidoPro
    {
        public string Erro, Nome;       // Nome: como aparece no endereco do site
        public Mira Mira;               // veio um codigo: nao precisa de internet
    }

    public class Pro
    {
        public string Nome, Url, Atualizado;
        public Mira Mira;
        public bool MiraAntiga;         // a pagina tem mira, mas nao nos pixels do CS2 de hoje
        public Dictionary<string, string> Campos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);     // "secao/campo" -> texto do site
        public List<string> NaoEntendi = new List<string>();
        public string Campo(string secao, string nome) { string v; return Campos.TryGetValue(secao + "/" + nome, out v) ? v : null; }
    }

    public class ItemPro
    {
        public string Rotulo, Meu, Dele, Aviso;
        public bool Igual, Marcado = true;
        public List<Op> Ops = new List<Op>();
    }

    public class GrupoPro
    {
        public string Id, Titulo, Nota, Icone;
        public string Motivo;           // por que nao da para aplicar; null se da
        public string SeloIgual = "Já está igual";
        public bool Marcado = true, LinhaALinha;
        public List<ItemPro> Itens = new List<ItemPro>();
        public bool Igual { get { return Itens.All(i => i.Igual); } }

        public Ajuste Ajuste()
        {
            var a = new Ajuste();
            a.Id = "cs2-pro-" + Id; a.Titulo = "Config de um pro no CS2: " + Titulo.ToLowerInvariant(); a.Secao = "cs2"; a.Icone = Icone;
            var ops = Itens.Where(i => !i.Igual && (!LinhaALinha || i.Marcado)).SelectMany(i => i.Ops).ToList();
            a.CriaOps = () => ops;
            a.NaoSeAplica = () => Motivo ?? (Cs2Config.Rodando() ? "feche o CS2 antes (ele regrava o arquivo ao sair)" : null);
            return a;
        }
    }

    // Config de um pro no CS2. A pagina do site so e aberta quando a pessoa pede, uma de cada vez. O app roda como
    // administrador e grava em arquivo, entao da pagina so passa campo desta lista e valor dentro da faixa do jogo.
    public static class ConfigPro
    {
        public static string Base = "https://prosettings.net/players/";
        public const string ListaDePros = "https://prosettings.net/lists/cs2/";
        const long Limite = 3 * 1024 * 1024;
        public static readonly string[] Grupos = { "mira", "resolucao", "video", "viewmodel", "radar", "sensibilidade" };

        // ---- o que a pessoa colou ----
        public static PedidoPro Entende(string texto)
        {
            var p = new PedidoPro();
            texto = (texto ?? "").Trim().Trim('"', '<', '>');
            if (texto.Length == 0) { p.Erro = "Cole o link do ProSettings, o nome do pro ou um código de mira."; return p; }
            if (Mira.PareceCodigo(texto))
            {
                try { p.Mira = Mira.DoCodigo(texto); }
                catch (FormatException e) { p.Erro = char.ToUpper(e.Message[0]) + e.Message.Substring(1) + "."; }
                return p;
            }
            if (texto.Contains("/") || texto.IndexOf("prosettings.net", StringComparison.OrdinalIgnoreCase) >= 0 || texto.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            {
                Uri u;
                if (!Uri.TryCreate(texto.Contains("://") ? texto : "https://" + texto, UriKind.Absolute, out u) || !DoSite(u.Host)) { p.Erro = "Só sei ler páginas do prosettings.net."; return p; }
                Match m = Regex.Match(u.AbsolutePath, "^/players/([a-z0-9][a-z0-9-]{0,39})/?$", RegexOptions.IgnoreCase);
                if (!m.Success) { p.Erro = "Este link não é da página de um jogador. O certo parece com prosettings.net/players/nome-do-pro."; return p; }
                p.Nome = m.Groups[1].Value.ToLowerInvariant();
                return p;
            }
            string nome = Regex.Replace(Regex.Replace(Catalogo.Simples(texto), "[ _.]+", "-"), "[^a-z0-9-]", "").Trim('-');
            if (nome.Length == 0 || nome.Length > 40) p.Erro = "Não entendi esse nome. Cole o link da página do pro no prosettings.net.";
            else p.Nome = nome;
            return p;
        }

        static bool DoSite(string host) { return host.Equals("prosettings.net", StringComparison.OrdinalIgnoreCase) || host.Equals("www.prosettings.net", StringComparison.OrdinalIgnoreCase); }

        // Vale para o primeiro endereco e para cada redirecionamento
        public static bool Permitido(Uri u)
        {
            var b = new Uri(Base);
            if (b.Host != "prosettings.net") return u.Scheme == b.Scheme && u.Host == b.Host && u.Port == b.Port;      // servidor de teste
            return u.Scheme == "https" && u.IsDefaultPort && DoSite(u.Host);
        }

        public static Pro Busca(string nome)
        {
            string url = Base + nome + "/";
            Pro p = Le(Rede.Pagina(url, Limite, Permitido));
            p.Url = url;
            if (string.IsNullOrEmpty(p.Nome)) p.Nome = nome;
            return p;
        }

        public static bool NaoAchou(Exception e)
        {
            var w = e as WebException;
            var r = w == null ? null : w.Response as HttpWebResponse;
            return r != null && (r.StatusCode == HttpStatusCode.NotFound || r.StatusCode == HttpStatusCode.Gone);
        }

        public static string ExplicaErro(Exception e)
        {
            var w = e as WebException;
            if (e is RegexMatchTimeoutException) return "a página veio de um jeito que o app não entende";
            if (w == null) return Sistema.Explica(e);
            var r = w.Response as HttpWebResponse;
            if (r == null) return "sem conexão com o prosettings.net";
            int c = (int)r.StatusCode;
            return c == 403 || c == 429 ? "o site não deixou o app abrir a página (erro " + c + ")" : "o site respondeu com erro " + c;
        }

        // ---- a pagina ----
        static readonly TimeSpan Prazo = TimeSpan.FromSeconds(3);
        static readonly Regex Partes = new Regex("<section id=\"(?<s>[a-z0-9_]{1,40})\"(?<a>[^>]{0,300})>|<tr[^>]{0,200}data-field=\"(?<c>[a-z0-9_-]{1,60})\"[^>]{0,100}>\\s*<th[^>]{0,100}>(?<r>[^<]{0,80})</th>\\s*<td[^>]{0,100}>(?<v>[^<]{0,80})</td>",
                                                 RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, Prazo);

        static string Limpa(string s)
        {
            s = Regex.Replace(WebUtility.HtmlDecode(s ?? ""), "[\\s\\p{C}]+", " ").Trim();
            return s.Length > 120 ? s.Substring(0, 120) + "..." : s;
        }

        static string Primeiro(string html, string padrao)
        {
            Match m = Regex.Match(html, padrao, RegexOptions.IgnoreCase | RegexOptions.Singleline, Prazo);
            return m.Success ? Limpa(m.Groups[1].Value) : null;
        }

        // So as tabelas: comentario de visitante e codigo solto na pagina nao entram
        public static Pro Le(string html)
        {
            var p = new Pro();
            p.Nome = Primeiro(html, "<h1[^>]{0,100}>([^<]{1,60})</h1>");
            string quando = Primeiro(html, "class=\"last_updated\"[^>]{0,50}>.{0,60}?<time datetime=\"([0-9T:+-]{10,30})\""); DateTime d;
            if (quando != null && DateTime.TryParseExact(quando.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) p.Atualizado = d.ToString("dd/MM/yyyy");
            string secao = "";
            foreach (Match m in Partes.Matches(html))
            {
                if (m.Groups["s"].Success)
                {
                    // parte de dentro (video, imagem do monitor...) continua contando para a secao de fora
                    if (m.Groups["a"].Value.IndexOf("section--child", StringComparison.Ordinal) < 0) secao = m.Groups["s"].Value;
                    continue;
                }
                string chave = secao + "/" + m.Groups["c"].Value;
                if (!p.Campos.ContainsKey(chave)) p.Campos[chave] = Limpa(m.Groups["v"].Value);
            }
            string abre = Primeiro(html, "<section id=\"cs2_launch_options\".{0,400}?<pre[^>]{0,60}>([^<]{1,400})</pre>");
            if (abre != null) p.Campos["cs2_launch_options/texto"] = abre;
            if (!p.Campos.Keys.Any(k => k.StartsWith("cs2_"))) throw new InvalidDataException(p.Nome != null && p.Campos.Count > 0
                ? "a página de " + p.Nome + " não tem config de CS2" : "não achei nenhuma config nesta página. O site pode ter mudado");

            if (p.Campos.Keys.Any(k => k.StartsWith("cs2_crosshair/")))
            {
                p.Mira = Mira.DosCampos(k => ValorDaMira(k, p.Campo("cs2_crosshair", k)));
                p.MiraAntiga = p.Mira == null;
                if (p.Mira != null && p.Mira.Precisao == 0) p.Mira.Precisao = 1;        // para o jogo, 0 e 1 sao a mesma linha fina
            }
            foreach (CampoPro c in Lista)
            {
                string t = p.Campo(c.Secao, c.Nome);
                if (t != null && c.Valor(t) == null) p.NaoEntendi.Add(c.Rotulo + " (" + t + ")");
            }
            string r = p.Campo("cs2_video_settings", "resolution"); int w, h;
            if (r != null && !Resolucao(p, out w, out h)) p.NaoEntendi.Add("Resolução (" + r + ")");
            return p;
        }

        static string ValorDaMira(string campo, string texto)
        {
            if (texto == null) return null;
            switch (campo)
            {
                case "cl_crosshairstyle":
                    int i = Array.FindIndex(EstilosDoSite, l => l.Split('|').Contains(texto.ToLowerInvariant()));
                    return i >= 0 ? i.ToString() : texto;
                case "cl_crosshair_drawoutline":
                    string t = texto.ToLowerInvariant();
                    return t == "no" || t == "none" || t == "no outline" ? "0" : t == "yes" || t.StartsWith("full") ? "1" : t.StartsWith("half") ? "2" : texto;
                case "cl_crosshairdot": case "cl_crosshair_t": case "cl_crosshair_recoil": case "cl_ironsight_usecrosshaircolor":
                    return SimNao(texto) ?? texto;
                default: return texto;
            }
        }

        static readonly string[] EstilosDoSite = { "dynamic cross", "dynamic circle", "dynamic cross (classic)|dynamic cross (legacy)|classic", "static circle", "static cross",
            "dynamic cross (legacy/shot feedback)|static cross (shot feedback)|legacy", "dot only", "dynamic quadrant|dynamic quad", "static square", "static quadrant|static quad" };

        static string SimNao(string t)
        {
            t = t.ToLowerInvariant();
            return t == "yes" || t == "true" || t == "enabled" || t == "on" || t == "1" ? "1" : t == "no" || t == "false" || t == "disabled" || t == "off" || t == "0" ? "0" : null;
        }

        public static bool Resolucao(Pro p, out int w, out int h)
        {
            w = h = 0;
            Match m = Regex.Match(p.Campo("cs2_video_settings", "resolution") ?? "", @"^(\d{3,5})\s*[x×]\s*(\d{3,5})$");
            return m.Success && int.TryParse(m.Groups[1].Value, out w) && int.TryParse(m.Groups[2].Value, out h) && w >= 640 && h >= 480 && w <= 15360 && h <= 8640;
        }

        // ---- campos que o app sabe aplicar ----
        class Opcao { public string Site, Valor, Mostra; public double Peso; }

        class CampoPro
        {
            public string Grupo, Secao, Nome, Chave, Rotulo, Aviso;
            public int Arquivo;                 // 0 video, 1 da pessoa, 2 do PC
            public Opcao[] Opcoes;              // null = numero
            public double Min, Max;

            public string Valor(string site)
            {
                if (Opcoes != null) { Opcao o = Opcoes.FirstOrDefault(x => string.Equals(x.Site, site, StringComparison.OrdinalIgnoreCase)) ?? (SimNao(site) == null ? null : Opcoes.FirstOrDefault(x => x.Site == "sn" + SimNao(site))); return o == null ? null : o.Valor; }
                double v;
                if (!double.TryParse(site, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) || v < Min || v > Max) return null;
                return v.ToString("0.###", CultureInfo.InvariantCulture);
            }
            public Opcao De(string arquivo) { return Opcoes == null || arquivo == null ? null : Opcoes.FirstOrDefault(o => OpCs2.MesmoValor(o.Valor, arquivo)); }
            public string Mostra(string arquivo) { if (arquivo == null) return "—"; if (Opcoes == null) return Numero(arquivo); Opcao o = De(arquivo); return o == null ? arquivo : o.Mostra; }
        }

        static string Numero(string s)
        {
            double v;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR")) : s;
        }

        // "nome no site=valor no arquivo=nome em portugues", do mais leve para o mais pesado
        static Opcao[] Op(params string[] linhas)
        {
            return linhas.Select((l, i) => { string[] p = l.Split('='); return new Opcao { Site = p[0], Valor = p[1], Mostra = p[2], Peso = i }; }).ToArray();
        }
        static Opcao[] SN() { return Op("sn0=0=Não", "sn1=1=Sim"); }

        const string Pesa = "Pesa mais que o seu: pode baixar o FPS.";

        static CampoPro V(string nome, string chave, string rotulo, string aviso, Opcao[] opcoes)
        { return new CampoPro { Grupo = "video", Secao = "cs2_video_settings", Nome = nome, Chave = chave, Rotulo = rotulo, Aviso = aviso, Opcoes = opcoes }; }
        static CampoPro N(string grupo, string secao, string nome, int arquivo, string chave, string rotulo, double min, double max)
        { return new CampoPro { Grupo = grupo, Secao = secao, Nome = nome, Arquivo = arquivo, Chave = chave, Rotulo = rotulo, Min = min, Max = max }; }

        // Valores conferidos nos presets (cfg/video_defaults_*.txt) e na tela de configuracoes do proprio CS2 1.42
        const string Msaa = "setting.msaa_samples", Cmaa = "setting.r_csgo_cmaa_enable";
        static readonly CampoPro[] Lista = MontaLista();
        static CampoPro[] MontaLista()
        {
            var l = new List<CampoPro>();
            CampoPro c = V("boost_player_contrast", "r_player_visibility_mode", "Contraste dos jogadores", null, Op("sn0=0=Desativado", "sn1=1=Ativado")); c.Arquivo = 2; l.Add(c);
            l.Add(V("wait_for_vertical_sync", "setting.mat_vsync", "Sincronização vertical", "Aumenta o atraso do mouse.", Op("sn0=0=Desativado", "sn1=1=Ativado")));
            // a chave certa sai em OpsAntisserrilhado: sao dois campos no arquivo
            l.Add(V("multisampling_anti-aliasing_mode", Msaa, "Antisserrilhado", Pesa, Op("None=0=Nenhum", "Disabled=0=Nenhum", "CMAA2=cmaa=CMAA2", "2x MSAA=2=2x MSAA", "4x MSAA=4=4x MSAA", "8x MSAA=8=8x MSAA")));
            l.Add(V("global_shadow_quality", "setting.videocfg_shadow_quality", "Sombras", Pesa, Op("Low=0=Baixa", "Medium=1=Média", "High=2=Alta", "Very High=3=Muito alta")));
            l.Add(V("dynamic_shadows", "setting.videocfg_dynamic_shadows", "Sombras dinâmicas", Pesa, Op("Sun Only=0=Apenas do sol", "All=1=Todas")));
            l.Add(V("model_texture_detail", "setting.videocfg_texture_detail", "Modelos e texturas", Pesa, Op("Low=0=Baixo", "Medium=1=Médio", "High=2=Alto")));
            l.Add(V("texture_filtering_mode", "setting.r_texturefilteringquality", "Filtragem das texturas", null, Op("Bilinear=0=Bilinear", "Trilinear=1=Trilinear", "Anisotropic 2x=2=Anisotrópico 2x",
                "Anisotropic 4x=3=Anisotrópico 4x", "Anisotropic 8x=4=Anisotrópico 8x", "Anisotropic 16x=5=Anisotrópico 16x")));
            l.Add(V("shader_detail", "setting.shaderquality", "Sombreadores", Pesa, Op("Low=0=Baixo", "High=1=Alto")));
            l.Add(V("particle_detail", "setting.videocfg_particle_detail", "Partículas", Pesa, Op("Low=0=Baixo", "Medium=1=Médio", "High=2=Alto", "Very High=3=Muito alto")));
            l.Add(V("ambient_occlusion", "setting.videocfg_ao_detail", "Oclusão de ambiente", Pesa, Op("Disabled=0=Desativado", "Medium=2=Médio", "High=3=Alto")));
            l.Add(V("high_dynamic_range", "setting.videocfg_hdr_detail", "High Dynamic Range", Pesa, Op("Performance=3=Desempenho", "Quality=-1=Qualidade")));
            l.Add(V("fidelityfx_super_resolution", "setting.videocfg_fsr_detail", "FidelityFX Super Resolution", Pesa, Op("Performance=4=Desempenho", "Balanced=3=Equilibrado", "Quality=2=Qualidade",
                "Ultra Quality=1=Ultraqualidade", "Disabled (Highest Quality)=0=Desativado", "Disabled=0=Desativado")));

            l.Add(N("viewmodel", "cs2_viewmodel", "viewmodel_fov", 1, "viewmodel_fov", "Campo de visão (FOV)", 54, 68));
            l.Add(N("viewmodel", "cs2_viewmodel", "viewmodel_offset_x", 1, "viewmodel_offset_x", "Posição X", -2.5, 2.5));
            l.Add(N("viewmodel", "cs2_viewmodel", "viewmodel_offset_y", 1, "viewmodel_offset_y", "Posição Y", -2, 2));
            l.Add(N("viewmodel", "cs2_viewmodel", "viewmodel_offset_z", 1, "viewmodel_offset_z", "Posição Z", -2, 2));

            l.Add(N("radar", "cs2_radar", "cl_radar_scale", 2, "cl_radar_scale", "Zoom do radar", 0.25, 1));
            l.Add(N("radar", "cs2_radar", "cl_radar_hud_scale", 2, "cl_hud_radar_scale", "Tamanho do radar", 0.8, 1.3));
            foreach (string s in new[] { "cl_radar_always_centered=Radar centrado em você", "cl_radar_rotate=Radar gira com você", "cl_radar_square_with_scoreboard=Radar quadrado com o placar" })
                l.Add(new CampoPro { Grupo = "radar", Secao = "cs2_radar", Nome = s.Split('=')[0], Chave = s.Split('=')[0], Rotulo = s.Split('=')[1], Arquivo = 2, Opcoes = SN() });
            l.Add(N("radar", "cs2_hud", "hud_scaling", 2, "hud_scaling", "Tamanho da interface", 0.5, 1.5));
            l.Add(new CampoPro { Grupo = "radar", Secao = "cs2_hud", Nome = "cl_hud_color", Chave = "cl_hud_color", Rotulo = "Cor da interface", Arquivo = 2, Opcoes = Op("Team Color=0=Cor da equipe", "White=1=Branco",
                "Bright White=2=Branco brilhante", "Light Blue=3=Azul-claro", "Blue=4=Azul", "Purple=5=Roxo", "Red=6=Vermelho", "Orange=7=Laranja", "Yellow=8=Amarelo", "Green=9=Verde", "Aqua=10=Turquesa", "Pink=11=Rosa", "Teammate Color=12=Cor do aliado") });
            return l.ToArray();
        }

        // ---- o que mudaria neste PC ----
        class Arquivos
        {
            public string[] Caminhos;
            public Dictionary<string, string>[] Dados;
            public Arquivos(Cs2Info cs)
            {
                Caminhos = new[] { cs.ArquivoVideo, cs.ArquivoUsuario, cs.ArquivoMaquina };
                Dados = Caminhos.Select(c => Cs2Config.Le(c)).ToArray();
            }
            // O jogo guarda alguns com sufixo: hud_scaling$3. Fora do arquivo de video, o que nao esta la fica de fora.
            public string Chave(int arquivo, string nome)
            {
                if (arquivo == 0 || Dados[arquivo].ContainsKey(nome)) return Caminhos[arquivo] == null ? null : nome;
                return Dados[arquivo].Keys.FirstOrDefault(k => k.StartsWith(nome + "$", StringComparison.OrdinalIgnoreCase));
            }
            public string Le(int arquivo, string nome) { string k = Chave(arquivo, nome), v; return k != null && Dados[arquivo].TryGetValue(k, out v) ? v : null; }

            // false se o jogo nao tem este campo
            public bool Poe(ItemPro i, int arquivo, string nome, string valor)
            {
                string k = Chave(arquivo, nome);
                if (k == null) return false;
                string atual = Le(arquivo, nome);
                if (atual == "true" || atual == "false") valor = valor == "0" ? "false" : "true";
                i.Ops.Add(new OpCs2(Caminhos[arquivo], k, valor));
                return true;
            }
        }

        public const string SemArquivo = "Abra o CS2 uma vez nesta conta: é ele que cria o arquivo de configurações.";

        public static List<GrupoPro> Compara(Pro p, Cs2Info cs, InfoMonitor tela, int dpi)
        {
            var arq = new Arquivos(cs);
            var l = new List<GrupoPro>();
            if (p.Mira != null || p.MiraAntiga) l.Add(GrupoMira(p, arq));
            GrupoPro g = GrupoResolucao(p, arq, tela);
            if (g != null) l.Add(g);

            g = GrupoDe(p, arq, "video", "Vídeo", Icones.Video, 0);
            g.LinhaALinha = true; g.Nota = "O que pesa mais que o seu vem desmarcado: os pros usam PCs muito fortes.";
            l.Add(g);
            g = GrupoDe(p, arq, "viewmodel", "Posição da arma", Icones.Mao, 1);
            // com uma posicao pronta escolhida no menu, o jogo ignora X, Y e Z
            if (g.Itens.Count > 0 && arq.Le(2, "viewmodel_presetpos") != null && arq.Le(2, "viewmodel_presetpos") != "0")
            {
                string pos = arq.Le(2, "viewmodel_presetpos");
                var i = new ItemPro { Rotulo = "Posição no menu do jogo", Meu = pos == "1" ? "Monitor" : pos == "2" ? "TV ou telão" : pos == "3" ? "Clássica" : pos, Dele = "Personalizada" };
                arq.Poe(i, 2, "viewmodel_presetpos", "0");
                g.Itens.Insert(0, i);
            }
            l.Add(g);
            l.Add(GrupoDe(p, arq, "radar", "Radar e interface", Icones.Filtro, 2));
            g = GrupoSensibilidade(p, arq, dpi);
            if (g != null) l.Add(g);
            return l.Where(x => x.Itens.Count > 0 || x.Motivo != null).ToList();
        }

        static void Termina(GrupoPro g)
        {
            foreach (ItemPro i in g.Itens) i.Igual = i.Ops.All(o => o.NoAlvo());
        }

        static GrupoPro GrupoDe(Pro p, Arquivos arq, string id, string titulo, string icone, int principal)
        {
            var g = new GrupoPro { Id = id, Titulo = titulo, Icone = icone };
            bool tem = false;
            foreach (CampoPro c in Lista.Where(x => x.Grupo == id))
            {
                string site = p.Campo(c.Secao, c.Nome), valor = site == null ? null : c.Valor(site);
                if (valor == null) continue;
                tem = true;
                var i = new ItemPro { Rotulo = c.Rotulo };
                string meu = arq.Le(c.Arquivo, c.Chave);
                if (c.Chave == Msaa)
                {
                    meu = arq.Le(0, Cmaa) == "1" ? "cmaa" : meu == "1" ? "0" : meu;
                    arq.Poe(i, 0, Msaa, valor == "cmaa" ? "0" : valor); arq.Poe(i, 0, Cmaa, valor == "cmaa" ? "1" : "0");
                }
                else if (!arq.Poe(i, c.Arquivo, c.Chave, valor)) continue;
                i.Meu = c.Mostra(meu); i.Dele = c.Mostra(valor);
                Opcao a = c.De(meu), b = c.De(valor);
                if (c.Aviso != null && b != null && (a == null || b.Peso > a.Peso) && b.Valor != (a == null ? null : a.Valor)) { i.Aviso = c.Aviso; i.Marcado = false; }
                g.Itens.Add(i);
            }
            Termina(g);
            if (g.Itens.Count == 0 && tem) g.Motivo = SemArquivo;
            return g;
        }

        static GrupoPro GrupoMira(Pro p, Arquivos arq)
        {
            var g = new GrupoPro { Id = "mira", Titulo = "Mira", Icone = Icones.Mira };
            if (p.Mira == null) { g.Motivo = "A mira deste pro está num formato que o app não entende. Pode ser a antiga, de antes de o CS2 medir em pixels."; g.Marcado = false; return g; }
            Mira d = p.Mira, m = Mira.DosCampos(k => arq.Le(1, k));
            Action<string, Func<Mira, string>, string[]> linha = (rotulo, mostra, chaves) =>
            {
                var i = new ItemPro { Rotulo = rotulo, Meu = m == null ? "—" : mostra(m), Dele = mostra(d) };
                foreach (var c in d.Campos().Where(x => chaves.Contains(x.Key))) arq.Poe(i, 1, c.Key, c.Value);
                if (i.Ops.Count > 0) g.Itens.Add(i);
            };
            linha("Estilo", x => Mira.Estilos[x.Estilo], new[] { "cl_crosshairstyle" });
            linha("Tamanho", x => x.Tamanho + " px", new[] { "cl_crosshair_length" });
            linha("Espessura", x => x.Espessura + " px", new[] { "cl_crosshair_thickness" });
            linha("Espaçamento", x => x.Espaco + " px", new[] { "cl_crosshair_gap" });
            linha("Altura da tela de origem", x => x.Altura + " px", new[] { "cl_crosshair_screen_height" });
            linha("Cor", x => x.R + ", " + x.G + ", " + x.B + (x.A < 255 ? " (" + Math.Round(x.A / 2.55) + "%)" : ""), new[] { "cl_crosshaircolor_r", "cl_crosshaircolor_g", "cl_crosshaircolor_b", "cl_crosshaircolor_a" });
            linha("Contorno", x => x.Contorno == 0 ? "Sem contorno" : x.Contorno == 1 ? "Completo" : "Meio", d.Contorno == 0 ? new[] { "cl_crosshair_drawoutline" } : new[] { "cl_crosshair_drawoutline", "cl_crosshairoutline_r", "cl_crosshairoutline_g", "cl_crosshairoutline_b", "cl_crosshairoutline_a" });
            linha("Ponto central", x => x.Ponto ? "Sim" : "Não", new[] { "cl_crosshairdot" });
            linha("Estilo em T", x => x.T ? "Sim" : "Não", new[] { "cl_crosshair_t" });
            linha("Segue o coice", x => x.SegueCoice ? "Sim" : "Não", new[] { "cl_crosshair_recoil" });
            // nas miras paradas estes nao fazem nada
            if (d.Dinamica) linha("Abertura", x => "até " + x.LimiteAbertura + ", divide em " + x.Divisao, new[] { "cl_crosshair_dynamic_spread_limit", "cl_crosshair_dynamic_splitdist", "cl_crosshair_dynamic_splitalpha_innermod",
                "cl_crosshair_dynamic_splitalpha_outermod", "cl_crosshair_dynamic_maxdist_splitratio" });
            linha("Ponto da luneta", x => Numero(x.EscalaLuneta.ToString(CultureInfo.InvariantCulture)) + (x.LunetaComCor ? ", com a cor da mira" : ""), new[] { "cl_ironsight_dot_scale", "cl_ironsight_usecrosshaircolor" });
            if (d.Precisao.HasValue) linha("Linhas da luneta", x => !x.Precisao.HasValue ? "—" : x.Precisao <= 1 ? "Finas" : x.Precisao + " px", new[] { "cl_crosshair_sniper_width" });
            Termina(g);
            // sem os campos novos no arquivo, o jogo ainda nao abriu depois de setembro: so o codigo funciona
            if (!g.Itens.Any(i => i.Rotulo == "Tamanho") || !g.Itens.Any(i => i.Rotulo == "Altura da tela de origem")) { g.Motivo = SemArquivo; g.Marcado = false; g.Itens.Clear(); }
            return g;
        }

        // O CS2 so fica em resolucao que a placa lista: fora dela, ele troca sozinho pela mais perto ao abrir (1280x960 vira
        // 1280x1024, que ja e outra proporcao). Entao a troca e feita aqui, mantendo a proporcao do pro, e explicada.
        static GrupoPro GrupoResolucao(Pro p, Arquivos arq, InfoMonitor tela)
        {
            int w, h;
            if (!Resolucao(p, out w, out h)) return null;
            var g = new GrupoPro { Id = "resolucao", Titulo = "Resolução", Icone = Icones.Monitor };
            if (arq.Caminhos[0] == null) { g.Motivo = SemArquivo; g.Marcado = false; return g; }
            int minhaW = Cs2Config.Inteiro(arq.Dados[0], "setting.defaultres"), minhaH = Cs2Config.Inteiro(arq.Dados[0], "setting.defaultresheight");
            bool mantem = false;
            if (!tela.Modos.Any(m => m[0] == w && m[1] == h))
            {
                string pro = w + "x" + h;
                int maiorW = tela.Modos.Select(m => m[0]).DefaultIfEmpty(0).Max(), maiorH = tela.Modos.Select(m => m[1]).DefaultIfEmpty(0).Max();
                bool cabe = w <= maiorW && h <= maiorH;
                string porque = "O pro joga em " + pro + (cabe ? ", que a sua placa não lista: o CS2 trocaria por outra ao abrir." : ", maior que o seu monitor (" + maiorW + "x" + maiorH + ").");
                string exata = cabe ? " Para ter a exata, crie a " + pro + " em " + OndeCriar() + " e busque de novo." : "";
                int wPro = w, hPro = h;
                List<int[]> iguais = tela.Modos.Where(m => MesmaProporcao(m[0], m[1], wPro, hPro)).OrderBy(m => Math.Abs(m[1] - hPro)).ToList();
                if (iguais.Count == 0) { g.Motivo = porque + exata; g.Marcado = false; return g; }
                mantem = iguais.Any(m => m[0] == minhaW && m[1] == minhaH);
                w = mantem ? minhaW : iguais[0][0]; h = mantem ? minhaH : iguais[0][1];
                g.Nota = porque + (mantem ? " A sua " + w + "x" + h + " já tem a mesma proporção, então fica." : " A mais perto com a mesma proporção é a " + w + "x" + h + ".") + exata;
                g.SeloIgual = "Mesma proporção";
            }
            int hz = tela.Modos.Where(m => m[0] == w && m[1] == h).Max(m => m[2]);

            ItemPro i;
            if (!mantem)
            {
                i = new ItemPro { Rotulo = "Resolução", Meu = minhaW + "x" + minhaH, Dele = w + "x" + h };
                arq.Poe(i, 0, "setting.defaultres", w.ToString()); arq.Poe(i, 0, "setting.defaultresheight", h.ToString());
                double r = (double)w / h;
                arq.Poe(i, 0, "setting.aspectratiomode", r < 1.45 ? "0" : r < 1.69 ? "2" : "1");        // 4:3, 16:10, 16:9
                g.Itens.Add(i);
            }

            i = new ItemPro { Rotulo = "Frequência", Dele = hz + " Hz (o máximo do seu monitor)" };
            int den = Math.Max(1, Cs2Config.Inteiro(arq.Dados[0], "setting.refreshrate_denominator"));
            i.Meu = Cs2Config.Inteiro(arq.Dados[0], "setting.refreshrate_numerator") / den + " Hz";
            arq.Poe(i, 0, "setting.refreshrate_numerator", hz.ToString()); arq.Poe(i, 0, "setting.refreshrate_denominator", "1");
            g.Itens.Add(i);

            string modo = (p.Campo("cs2_video_settings", "display_mode") ?? "").ToLowerInvariant();
            if (modo == "fullscreen" || modo == "fullscreen windowed")
            {
                i = new ItemPro { Rotulo = "Modo de tela", Meu = Cs2Config.ModoTela(arq.Dados[0]), Dele = modo == "fullscreen" ? "Tela cheia" : "Tela cheia em janela" };
                arq.Poe(i, 0, "setting.fullscreen", "1"); arq.Poe(i, 0, "setting.coop_fullscreen", modo == "fullscreen" ? "0" : "1");
                g.Itens.Add(i);
            }
            Termina(g);
            return g;
        }

        static bool MesmaProporcao(int w, int h, int w2, int h2) { return Math.Abs((double)w / h - (double)w2 / h2) <= 0.02; }

        static string OndeCriar()
        {
            string g = Hardware.FabricanteGpu();
            return g == "AMD" ? "AMD Software > Tela > Resoluções personalizadas" : g == "NVIDIA" ? "Painel de Controle NVIDIA > Alterar resolução > Personalizar" : "resoluções personalizadas, no programa da placa de vídeo";
        }

        // Para o mouse andar igual: o que importa e o DPI vezes a sensibilidade
        public static double? Sensibilidade(Pro p, int dpi)
        {
            double d, s;
            if (dpi < 50 || dpi > 64000) return null;
            if (!double.TryParse(p.Campo("cs2_mouse", "dpi") ?? "", NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out d) ||
                !double.TryParse(p.Campo("cs2_mouse", "sensitivity") ?? "", NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out s)) return null;
            double r = Math.Round(d * s / dpi, 3);
            return r >= 0.01 && r <= 20 ? (double?)r : null;
        }

        static GrupoPro GrupoSensibilidade(Pro p, Arquivos arq, int dpi)
        {
            if (p.Campo("cs2_mouse", "sensitivity") == null || p.Campo("cs2_mouse", "dpi") == null) return null;
            var g = new GrupoPro { Id = "sensibilidade", Titulo = "Sensibilidade", Icone = Icones.Velocidade, Marcado = false };
            g.Nota = "O pro usa " + Numero(p.Campo("cs2_mouse", "sensitivity")) + " em " + Numero(p.Campo("cs2_mouse", "dpi")) + " DPI. O app converte para o seu DPI, e a mira anda igual.";
            if (dpi <= 0) { g.Motivo = "Diga o DPI do seu mouse para converter."; return g; }
            double? s = Sensibilidade(p, dpi);
            if (s == null) { g.Motivo = "Não deu para converter com " + dpi + " DPI."; return g; }
            var i = new ItemPro { Rotulo = "Sensibilidade", Meu = Numero(arq.Le(1, "sensitivity") ?? "—"), Dele = Numero(s.Value.ToString(CultureInfo.InvariantCulture)) + " no seu DPI" };
            if (arq.Poe(i, 1, "sensitivity", s.Value.ToString("0.###", CultureInfo.InvariantCulture))) g.Itens.Add(i);
            double z;
            if (double.TryParse(p.Campo("cs2_mouse", "zoom_sensitivity_ratio_mouse") ?? "", NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out z) && z > 0 && z <= 5)
            {
                i = new ItemPro { Rotulo = "Com a luneta", Meu = Numero(arq.Le(1, "zoom_sensitivity_ratio") ?? "—"), Dele = Numero(z.ToString(CultureInfo.InvariantCulture)) };
                if (arq.Poe(i, 1, "zoom_sensitivity_ratio", z.ToString("0.###", CultureInfo.InvariantCulture))) g.Itens.Add(i);
            }
            Termina(g);
            if (g.Itens.Count == 0) g.Motivo = SemArquivo;
            return g;
        }

        // Para ver, sem aplicar: fica no driver, no monitor, no mouse ou ja tem cartao proprio
        public static List<KeyValuePair<string, string>> SoParaVer(Pro p)
        {
            var l = new List<KeyValuePair<string, string>>();
            Action<string, string> poe = (r, v) => { if (!string.IsNullOrEmpty(v)) l.Add(new KeyValuePair<string, string>(r, v)); };
            string e = p.Campo("cs2_video_settings", "scaling_mode");
            poe("Imagem", e == "Stretched" ? "Esticada" : e == "Black Bars" ? "Com barras pretas" : e == "Native" ? "Nativa" : e);
            poe("Brilho no jogo", p.Campo("cs2_video_settings", "brightness"));
            string fps = p.Campo("cs2_video_settings", "max_fps");
            poe("Limite de FPS", fps == "0" ? "Sem limite" : fps);
            string rx = p.Campo("cs2_video_settings", "nvidia_reflex_low_latency");
            poe("NVIDIA Reflex", rx == "Enabled" ? "Ligado" : rx == "Disabled" ? "Desligado" : rx == null ? null : rx.StartsWith("Enabled") ? "Ligado + Boost" : rx);
            string dpi = p.Campo("cs2_mouse", "dpi"), hz = p.Campo("cs2_mouse", "hz");
            poe("Mouse", dpi == null ? null : dpi + " DPI" + (hz == null ? "" : ", " + hz + " Hz"));
            poe("Vibração de cor", p.Campo("graphics_card", "digital_vibrance"));
            string abre = p.Campo("cs2_launch_options", "texto");
            poe("Opções de inicialização", abre != null && abre.StartsWith("-") || abre != null && abre.StartsWith("+") ? abre : null);
            return l;
        }

        // ---- aplicar e voltar ----
        public static Resultado Aplica(List<GrupoPro> grupos, string nome)
        {
            var ok = new List<string>(); var erros = new List<string>();
            foreach (GrupoPro g in grupos.Where(x => x.Marcado && x.Motivo == null))
            {
                Ajuste a = g.Ajuste();
                if (a.Ops().Count == 0) continue;
                Resultado r = a.Aplicar();
                if (r.Ok) ok.Add(g.Titulo.ToLowerInvariant()); else erros.Add(r.Mensagem);
            }
            if (erros.Count > 0) return Resultado.Falha((ok.Count > 0 ? "Aplicado: " + string.Join(", ", ok) + ". " : "") + string.Join(" ", erros));
            if (ok.Count == 0) return Resultado.Sucesso("Nada para mudar: o que você marcou já está igual.");
            return Resultado.Sucesso("Pronto: " + string.Join(", ", ok) + (nome == null ? "" : " de " + nome) + ". Abra o CS2 para ver.");
        }

        public static bool TemVolta() { return Grupos.Any(g => Backup.Tem("cs2-pro-" + g)); }

        // Dia em que a primeira config de pro foi aplicada
        public static string Desde()
        {
            var datas = Backup.Todos().Where(o => o.Ajuste != null && o.Ajuste.StartsWith("cs2-pro-")).Select(o => o.Quando).Where(q => q != null).OrderBy(q => q).ToList(); DateTime d;
            return datas.Count > 0 && DateTime.TryParse(datas[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d) ? d.ToString("dd/MM/yyyy") : null;
        }

        public static Resultado Volta()
        {
            if (Cs2Config.Rodando()) return Resultado.Falha("Feche o CS2 antes: ele regrava os arquivos ao sair.");
            var erros = new List<string>(); int n = 0;
            foreach (string id in Grupos.Where(g => Backup.Tem("cs2-pro-" + g)))
            {
                var a = new Ajuste(); a.Id = "cs2-pro-" + id; a.Titulo = "Config de um pro no CS2: " + id;
                Resultado r = a.Desfazer();
                if (r.Ok) n++; else erros.Add(r.Mensagem);
            }
            if (erros.Count > 0) return Resultado.Falha(string.Join(" ", erros));
            return Resultado.Sucesso(n == 0 ? "Você já está na sua config." : "A sua config voltou.");
        }
    }
}
