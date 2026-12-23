using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Sato_fps
{
    // O que vem dentro do atualizacao.json (a parte assinada)
    public class Novidade
    {
        public string Versao { get; set; }
        public string Data { get; set; }
        public long Tamanho { get; set; }
        public string Sha256 { get; set; }
        public List<string> Novidades { get; set; }
    }

    // Atualizacao pela internet. O app roda como administrador, entao nada do que baixa vale so por
    // estar no GitHub: a lista de novidades e assinada com uma chave que nao fica no repositorio,
    // e o .exe tem que bater com o tamanho e o SHA-256 que estao na parte assinada.
    public static class Atualizacao
    {
        public const string NomeArquivo = "atualizacao.json";
        const long LimiteLista = 256 * 1024, LimiteExe = 64L * 1024 * 1024;

        // Trocados so pelos testes
        public static string Chave = Versao.ChavePublica;
        public static string Base = Versao.Repositorio.Length == 0 ? null : "https://github.com/" + Versao.Repositorio + "/releases";
        public static string Atual = Versao.Texto;

        public static bool Existe { get { return !string.IsNullOrEmpty(Base) && !string.IsNullOrEmpty(Chave); } }

        class Envelope
        {
            public string Dados { get; set; }           // o JSON da Novidade, em base64
            public string Assinatura { get; set; }      // RSA PKCS#1 com SHA-256 sobre os bytes de Dados
        }

        // ---- versoes ----
        static readonly Regex Formato = new Regex(@"^\d{1,4}\.\d{1,4}(\.\d{1,4})?$");

        public static bool VersaoValida(string v) { return v != null && Formato.IsMatch(v); }

        // maior que zero se "a" e mais nova que "b"
        public static int Compara(string a, string b)
        {
            int[] x = a.Split('.').Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
            int[] y = b.Split('.').Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
            for (int i = 0; i < 3; i++)
            {
                int p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0;
                if (p != q) return p.CompareTo(q);
            }
            return 0;
        }

        // ---- lista assinada ----
        public static Novidade Abre(string envelope)
        {
            var json = new JavaScriptSerializer();
            Envelope e;
            try { e = json.Deserialize<Envelope>(envelope); }
            catch (Exception) { throw new InvalidDataException("o arquivo de atualização veio com problema"); }
            if (e == null || string.IsNullOrEmpty(e.Dados) || string.IsNullOrEmpty(e.Assinatura)) throw new InvalidDataException("o arquivo de atualização veio incompleto");
            byte[] dados, assinatura;
            try { dados = Convert.FromBase64String(e.Dados); assinatura = Convert.FromBase64String(e.Assinatura); }
            catch (FormatException) { throw new InvalidDataException("o arquivo de atualização veio com problema"); }
            if (!Assinado(dados, assinatura)) throw new InvalidDataException("a assinatura da atualização não confere, então ela foi recusada");
            var n = json.Deserialize<Novidade>(Encoding.UTF8.GetString(dados));
            if (n == null || !VersaoValida(n.Versao) || n.Tamanho <= 0 || n.Tamanho > LimiteExe || n.Sha256 == null || n.Sha256.Length != 64)
                throw new InvalidDataException("os dados da atualização estão incompletos");
            if (n.Novidades == null) n.Novidades = new List<string>();
            return n;
        }

        static bool Assinado(byte[] dados, byte[] assinatura)
        {
            if (string.IsNullOrEmpty(Chave)) return false;
            using (var rsa = new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false;
                rsa.FromXmlString(Chave);
                if (rsa.KeySize < 2048) return false;
                return rsa.VerifyData(dados, assinatura, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }
        }

        // ---- internet ----
        static byte[] Baixa(string url, long limite, Action<int> progresso, long esperado)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Sato_fps";                 // sem dado nenhum do PC
            req.Timeout = 15000; req.ReadWriteTimeout = 30000;
            req.AllowAutoRedirect = true; req.MaximumAutomaticRedirections = 5;
            req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.BypassCache);
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                if (url.StartsWith("https:", StringComparison.OrdinalIgnoreCase) && resp.ResponseUri.Scheme != "https")
                    throw new InvalidDataException("o download saiu da conexão segura");
                using (Stream s = resp.GetResponseStream())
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
        }

        public static string ExplicaErro(Exception e)
        {
            var w = e as WebException;
            if (w == null) return Sistema.Explica(e);
            var r = w.Response as HttpWebResponse;
            if (r != null && r.StatusCode == HttpStatusCode.NotFound) return "ainda não há nenhuma versão publicada";
            if (r != null) return "o GitHub respondeu com erro " + (int)r.StatusCode;
            return "sem conexão com o GitHub";
        }

        // Pergunta ao GitHub qual e a ultima versao. Lanca excecao se nao der.
        public static Novidade Procura()
        {
            string texto = Encoding.UTF8.GetString(Baixa(Base + "/latest/download/" + NomeArquivo, LimiteLista, null, 0));
            Novidade n = Abre(texto.TrimStart('\uFEFF'));
            try { if (Dados.Pasta != null && (Sistema.EhAdmin || Sistema.Simulado)) File.WriteAllText(Dados.Arquivo(NomeArquivo), texto, new UTF8Encoding(false)); } catch { }
            return n;
        }

        // A ultima resposta guardada, para mostrar a faixa sem perguntar de novo (a assinatura e conferida outra vez)
        public static Novidade Guardada()
        {
            try
            {
                if (!Existe || Dados.Pasta == null || !File.Exists(Dados.Arquivo(NomeArquivo))) return null;
                return Abre(File.ReadAllText(Dados.Arquivo(NomeArquivo), Encoding.UTF8).TrimStart('\uFEFF'));
            }
            catch { return null; }
        }

        public static bool MaisNova(Novidade n) { return n != null && Compara(n.Versao, Atual) > 0; }

        // No maximo uma consulta por dia, e so com o app aberto como administrador (para lembrar que ja consultou)
        public static bool HoraDeProcurar(Config cfg)
        {
            if (!Existe || !cfg.Atualizar || !Sistema.EhAdmin) return false;
            return cfg.ConsultaAtualizacao != DateTime.Now.ToString("yyyy-MM-dd");
        }

        public static byte[] BaixaExe(Novidade n, Action<int> progresso)
        {
            if (!MaisNova(n)) throw new InvalidDataException("a versão " + n.Versao + " não é mais nova que esta");
            byte[] exe = Baixa(Base + "/download/v" + n.Versao + "/Sato_fps.exe", n.Tamanho, progresso, n.Tamanho);
            Confere(n, exe);
            return exe;
        }

        public static void Confere(Novidade n, byte[] exe)
        {
            if (exe.LongLength != n.Tamanho) throw new InvalidDataException("o download veio incompleto");
            using (var sha = SHA256.Create())
            {
                string h = BitConverter.ToString(sha.ComputeHash(exe)).Replace("-", "");
                if (!string.Equals(h, n.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("o arquivo baixado não é o que foi publicado, então ele foi recusado");
            }
        }

        // ---- troca do .exe ----
        // O Windows deixa renomear um .exe em uso. O app antigo continua na memoria ate a versao nova
        // avisar que abriu (arquivo "marcador"); se ela nao avisar, o antigo volta para o lugar.
        // Devolve null se deu certo, ou o motivo.
        public static string Troca(string exe, byte[] novo, Func<string, string> argumentos, string marcador, int segundos)
        {
            string antigo = exe + ".antigo";
            string senha = Guid.NewGuid().ToString("N");
            try { if (File.Exists(antigo)) File.Delete(antigo); }
            catch (Exception e) { return "não consegui apagar " + Path.GetFileName(antigo) + ": " + Sistema.Explica(e); }
            try { if (File.Exists(marcador)) File.Delete(marcador); } catch { }
            try { File.Move(exe, antigo); }
            catch (Exception e) { return "não consegui trocar o arquivo: " + Sistema.Explica(e); }

            string erro = null;
            try
            {
                File.WriteAllBytes(exe, novo);
                var psi = new ProcessStartInfo(exe, argumentos(senha));
                psi.UseShellExecute = false;
                using (Process p = Process.Start(psi))
                {
                    var limite = DateTime.Now.AddSeconds(segundos);
                    while (true)
                    {
                        if (Avisou(marcador, senha)) break;
                        if (p.HasExited) { erro = "a versão nova fechou sozinha (código " + p.ExitCode + ")"; break; }
                        if (DateTime.Now > limite)
                        {
                            erro = "a versão nova não abriu em " + segundos + " segundos";
                            try { p.Kill(); p.WaitForExit(5000); } catch { }
                            break;
                        }
                        Thread.Sleep(200);
                    }
                }
            }
            catch (Exception e) { erro = "a versão nova não abriu: " + Sistema.Explica(e); }
            try { if (File.Exists(marcador)) File.Delete(marcador); } catch { }
            if (erro == null) return null;

            for (int i = 0; i < 20; i++)
            {
                try
                {
                    if (File.Exists(exe)) File.Delete(exe);
                    File.Move(antigo, exe);
                    return erro;
                }
                catch { Thread.Sleep(250); }
            }
            return erro + ". Não consegui devolver o arquivo antigo: ele está em " + antigo + ", tire o \".antigo\" do nome";
        }

        static bool Avisou(string marcador, string senha)
        {
            try { return File.Exists(marcador) && File.ReadAllText(marcador).Trim() == senha; }
            catch { return false; }
        }

        public static string Marcador { get { return Dados.Arquivo("atualizacao-abriu"); } }

        // A versao nova chama quando a janela apareceu
        public static void AvisaQueAbriu(string senha)
        {
            try { File.WriteAllText(Marcador, senha); } catch (Exception e) { Log.Escreve("atualizacao", "avisar", e.Message); }
        }

        // Apaga o .exe da versao anterior depois que ela sair da memoria
        public static void ApagaAntigo(string exe)
        {
            string antigo = exe + ".antigo";
            for (int i = 0; i < 40 && File.Exists(antigo); i++)
            {
                try { File.Delete(antigo); return; } catch { Thread.Sleep(500); }
            }
        }

        // Motivo para nao atualizar agora, ou null
        public static string Impedimento()
        {
            if (!Sistema.EhAdmin) return "Abra o Sato_fps como administrador para atualizar.";
            if (File.Exists(ModoJogo.ArquivoSessao)) return "O modo jogo está ligado. Atualize depois de jogar.";
            if (MedirQualquer.Atual() != null) return "Tem uma medição de FPS em andamento. Atualize depois.";
            foreach (Jogo j in Jogo.Todos) if (j.Rodando()) return "O " + j.Nome + " está aberto. Atualize depois de jogar.";
            return null;
        }
    }
}
