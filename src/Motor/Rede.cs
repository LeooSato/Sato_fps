using System;
using System.IO;
using System.Net;
using System.Text;

namespace Sato_fps
{
    // Tudo o que o app busca na internet passa por aqui: a atualizacao (GitHub) e a pagina do pro que a pessoa pedir.
    // Nunca leva dado do PC: so o endereco e o nome do app.
    public static class Rede
    {
        static HttpWebRequest Pedido(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Sato_fps";                 // sem dado nenhum do PC
            req.Timeout = 15000; req.ReadWriteTimeout = 30000;
            req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.BypassCache);
            return req;
        }

        static byte[] Le(Stream s, long limite, Action<int> progresso, long esperado)
        {
            using (var m = new MemoryStream())
            {
                var b = new byte[81920]; int n, ultimo = -1;
                while ((n = s.Read(b, 0, b.Length)) > 0)
                {
                    m.Write(b, 0, n);
                    if (m.Length > limite) throw new InvalidDataException("o download veio maior do que deveria");
                    if (progresso != null && esperado > 0)
                    {
                        int pct = (int)Math.Min(100, m.Length * 100 / esperado);
                        if (pct != ultimo) { ultimo = pct; progresso(pct); }
                    }
                }
                return m.ToArray();
            }
        }

        public static byte[] Baixa(string url, long limite, Action<int> progresso, long esperado)
        {
            HttpWebRequest req = Pedido(url);
            req.AllowAutoRedirect = true; req.MaximumAutomaticRedirections = 5;
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                if (url.StartsWith("https:", StringComparison.OrdinalIgnoreCase) && resp.ResponseUri.Scheme != "https")
                    throw new InvalidDataException("o download saiu da conexão segura");
                using (Stream s = resp.GetResponseStream()) return Le(s, limite, progresso, esperado);
            }
        }

        // Uma pagina so. "permitido" confere o endereco antes de cada pedido, inclusive quando o site manda para outro lugar.
        public static string Pagina(string url, long limite, Func<Uri, bool> permitido)
        {
            var u = new Uri(url);
            for (int volta = 0; volta < 4; volta++)
            {
                if (!permitido(u)) throw new InvalidDataException("o site mandou para outro endereço, então parei");
                HttpWebRequest req = Pedido(u.AbsoluteUri);
                req.AllowAutoRedirect = false;
                req.Accept = "text/html";
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    int codigo = (int)resp.StatusCode;
                    if (codigo >= 300 && codigo < 400)
                    {
                        string para = resp.Headers["Location"];
                        if (string.IsNullOrEmpty(para) || !Uri.TryCreate(u, para, out u)) throw new InvalidDataException("o site respondeu de um jeito que não entendi");
                        continue;
                    }
                    using (Stream s = resp.GetResponseStream()) return Encoding.UTF8.GetString(Le(s, limite, null, 0));
                }
            }
            throw new InvalidDataException("o site ficou mandando de uma página para outra");
        }
    }
}
