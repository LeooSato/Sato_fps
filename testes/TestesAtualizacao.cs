using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Sato_fps
{
    // Atualizacao com um servidor local de mentira: nada sai deste PC
    public static partial class Testes
    {
        // Servidor HTTP minimo em 127.0.0.1
        sealed class Servidor : IDisposable
        {
            readonly TcpListener porta = new TcpListener(IPAddress.Loopback, 0);
            public readonly Dictionary<string, byte[]> Arquivos = new Dictionary<string, byte[]>();
            public int Corta;               // corta a conexao depois de tantos bytes (download interrompido)
            public string Endereco;
            bool fim;

            public readonly Dictionary<string, string> Manda = new Dictionary<string, string>();       // caminho -> outro endereco

            public Servidor()
            {
                porta.Start();
                Endereco = "http://127.0.0.1:" + ((IPEndPoint)porta.LocalEndpoint).Port;
                var t = new Thread(Atende); t.IsBackground = true; t.Start();
            }

            void Atende()
            {
                while (!fim)
                {
                    try
                    {
                        using (TcpClient c = porta.AcceptTcpClient())
                        using (NetworkStream s = c.GetStream())
                        {
                            var leitor = new StreamReader(s, Encoding.ASCII);
                            string pedido = leitor.ReadLine(), l;
                            while (!string.IsNullOrEmpty(l = leitor.ReadLine())) { }
                            string caminho = (pedido ?? "GET / HTTP/1.1").Split(' ')[1];
                            byte[] corpo;
                            string para;
                            if (Manda.TryGetValue(caminho, out para))
                            {
                                byte[] r = Encoding.ASCII.GetBytes("HTTP/1.1 302 Found\r\nLocation: " + para + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                                s.Write(r, 0, r.Length);
                                continue;
                            }
                            bool achou = Arquivos.TryGetValue(caminho, out corpo);
                            if (!achou) corpo = new byte[0];
                            byte[] cab = Encoding.ASCII.GetBytes("HTTP/1.1 " + (achou ? "200 OK" : "404 Not Found") + "\r\nContent-Length: " + corpo.Length + "\r\nConnection: close\r\n\r\n");
                            s.Write(cab, 0, cab.Length);
                            s.Write(corpo, 0, Corta > 0 ? Math.Min(Corta, corpo.Length) : corpo.Length);
                        }
                    }
                    catch { }
                }
            }

            public void Dispose() { fim = true; porta.Stop(); }
        }

        static byte[] Assina(RSACryptoServiceProvider rsa, Novidade n)
        {
            byte[] dados = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(n));
            byte[] ass = rsa.SignData(dados, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return Encoding.UTF8.GetBytes("{\"Dados\":\"" + Convert.ToBase64String(dados) + "\",\"Assinatura\":\"" + Convert.ToBase64String(ass) + "\"}");
        }

        static string Sha(byte[] b) { using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(b)).Replace("-", ""); }

        static string Erro(Action a) { try { a(); return null; } catch (Exception e) { return Atualizacao.ExplicaErro(e); } }

        [Teste("atualizacao: assinatura e download")]
        static void TesteAtualizacao()
        {
            Confere(Atualizacao.Compara("1.10", "1.9") > 0 && Atualizacao.Compara("2.0", "1.99.99") > 0 && Atualizacao.Compara("1.1", "1.1.0") == 0 && Atualizacao.Compara("1.1", "1.2") < 0, "atualização: compara versões");
            Confere(Atualizacao.VersaoValida("1.2") && !Atualizacao.VersaoValida("1.2/../x") && !Atualizacao.VersaoValida("v1.2") && !Atualizacao.VersaoValida(null), "atualização: só aceita número de versão");
            Confere(Versao.ChavePublica.Contains("<Modulus>") && !Versao.ChavePublica.Contains("<D>") && !Versao.ChavePublica.Contains("<P>"), "atualização: o app só leva a parte pública da chave");

            string chaveAntes = Atualizacao.Chave, baseAntes = Atualizacao.Base, atualAntes = Atualizacao.Atual;
            var rsa = new RSACryptoServiceProvider(2048); rsa.PersistKeyInCsp = false;
            var outra = new RSACryptoServiceProvider(2048); outra.PersistKeyInCsp = false;
            var srv = new Servidor();
            try
            {
                Atualizacao.Chave = rsa.ToXmlString(false); Atualizacao.Base = srv.Endereco; Atualizacao.Atual = "1.1";
                byte[] exe = new byte[300000]; new Random(7).NextBytes(exe);
                var n = new Novidade { Versao = "1.2", Data = "2026-12-23", Tamanho = exe.Length, Sha256 = Sha(exe), Novidades = new List<string> { "Página Jogos", "Correção é ção" } };
                const string lista = "/latest/download/atualizacao.json", arq = "/download/v1.2/Sato_fps.exe";

                Confere(Erro(() => Atualizacao.Procura()) == "ainda não há nenhuma versão publicada", "atualização: sem release (404)");
                srv.Arquivos[lista] = Assina(rsa, n); srv.Arquivos[arq] = exe;
                Novidade lida = Atualizacao.Procura();
                Confere(lida.Versao == "1.2" && lida.Novidades[1] == "Correção é ção" && Atualizacao.MaisNova(lida), "atualização: lê e confere a lista");
                Confere(Atualizacao.Guardada() != null && Atualizacao.Guardada().Versao == "1.2", "atualização: guarda para não perguntar de novo");
                int ultimo = 0;
                Confere(Atualizacao.BaixaExe(lida, p => ultimo = p).Length == exe.Length && ultimo == 100, "atualização: baixa a versão nova");

                Atualizacao.Atual = "1.2"; Confere(!Atualizacao.MaisNova(lida), "atualização: versão igual não aparece");
                Atualizacao.Atual = "1.3"; Confere(!Atualizacao.MaisNova(lida) && Erro(() => Atualizacao.BaixaExe(lida, null)) != null, "atualização: recusa versão mais antiga");
                Atualizacao.Atual = "1.1";

                srv.Arquivos[lista] = Assina(outra, n);
                Confere((Erro(() => Atualizacao.Procura()) ?? "").Contains("assinatura"), "atualização: recusa assinatura de outra chave");
                string bom = Encoding.UTF8.GetString(Assina(rsa, n));
                var env = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(bom);
                env["Dados"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Convert.FromBase64String(env["Dados"])).Replace("1.2", "9.9")));
                srv.Arquivos[lista] = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(env));
                Confere((Erro(() => Atualizacao.Procura()) ?? "").Contains("assinatura"), "atualização: recusa lista alterada depois de assinada");
                srv.Arquivos[lista] = Encoding.UTF8.GetBytes("<html>erro</html>");
                Confere(Erro(() => Atualizacao.Procura()) != null, "atualização: recusa resposta que não é a lista");

                byte[] falso = (byte[])exe.Clone(); falso[1000] ^= 1;
                srv.Arquivos[arq] = falso;
                Confere((Erro(() => Atualizacao.BaixaExe(lida, null)) ?? "").Contains("não é o que foi publicado"), "atualização: recusa arquivo trocado");
                srv.Arquivos[arq] = new byte[exe.Length + 50000];
                Confere((Erro(() => Atualizacao.BaixaExe(lida, null)) ?? "").Contains("maior"), "atualização: para o download grande demais");
                srv.Arquivos[arq] = exe; srv.Corta = 100000;
                Confere(Erro(() => Atualizacao.BaixaExe(lida, null)) != null, "atualização: recusa download cortado");
                srv.Corta = 0;

                File.WriteAllText(Dados.Arquivo(Atualizacao.NomeArquivo), "{\"Dados\":\"e30=\",\"Assinatura\":\"AAAA\"}");
                Confere(Atualizacao.Guardada() == null, "atualização: lista guardada adulterada é ignorada");
                srv.Dispose();
                Confere(Erro(() => Atualizacao.Procura()) == "sem conexão com o GitHub", "atualização: sem internet não quebra");
            }
            finally { Atualizacao.Chave = chaveAntes; Atualizacao.Base = baseAntes; Atualizacao.Atual = atualAntes; srv.Dispose(); rsa.Dispose(); outra.Dispose(); }
        }

        // Troca do .exe: a "versao nova" e uma copia deste programa de testes. Os casos rodam ao mesmo tempo, cada um na sua pasta.
        [Teste("atualizacao: troca do .exe e volta para a antiga")]
        static void TesteTroca()
        {
            byte[] novo = File.ReadAllBytes(Process.GetCurrentProcess().MainModule.FileName), velho = Encoding.ASCII.GetBytes("versao antiga");
            Func<string, byte[], string, int, string[]> caso = (nome, exe, args, segundos) =>
            {
                string d = Path.Combine(pasta, "troca-" + nome), app = Path.Combine(d, "App.exe"), marca = Path.Combine(d, "abriu");
                Directory.CreateDirectory(d);
                File.WriteAllBytes(app, velho);
                string r = Atualizacao.Troca(app, exe, s => args.Replace("MARCA", "\"" + marca + "\"").Replace("SENHA", s), marca, segundos);
                return new[] { r, app };
            };
            string[] abre = null, fecha = null, trava = null, lixo = null, senha = null;
            System.Threading.Tasks.Parallel.Invoke(
                () => abre = caso("abre", novo, "--teste-abre MARCA SENHA", 20),
                () => fecha = caso("fecha", novo, "--teste-fecha", 20),
                () => trava = caso("trava", novo, "--teste-trava", 2),
                () => lixo = caso("lixo", Encoding.ASCII.GetBytes("isto nao e um programa"), "", 5),
                () => senha = caso("senha", novo, "--teste-abre MARCA senha-errada", 3));
            Confere(abre[0] == null && new FileInfo(abre[1]).Length == novo.Length, "troca: versão nova abriu e ficou no lugar (" + abre[0] + ")");
            Confere(File.Exists(abre[1] + ".antigo"), "troca: a antiga só sai depois");
            Atualizacao.ApagaAntigo(abre[1]);
            Confere(!File.Exists(abre[1] + ".antigo"), "troca: apaga a antiga");
            Func<string[], bool> voltou = x => x[0] != null && File.ReadAllText(x[1]) == "versao antiga" && !File.Exists(x[1] + ".antigo");
            Confere(voltou(fecha) && fecha[0].Contains("fechou sozinha"), "troca: nova que fecha sozinha volta para a antiga (" + fecha[0] + ")");
            Confere(voltou(trava) && trava[0].Contains("não abriu em"), "troca: nova que trava volta para a antiga (" + trava[0] + ")");
            Confere(voltou(lixo), "troca: arquivo que não é programa volta para a antiga (" + lixo[0] + ")");
            Confere(voltou(senha), "troca: aviso com senha errada não vale (" + senha[0] + ")");
        }

        // Quando este programa faz o papel da versao nova. Devolve -1 se nao for o caso.
        static int FazPapelDeVersaoNova(string[] args)
        {
            if (args.Length == 0) return -1;
            if (args[0] == "--teste-abre") { File.WriteAllText(args[1], args[2]); return 0; }
            if (args[0] == "--teste-fecha") return 3;
            if (args[0] == "--teste-trava") { Thread.Sleep(60000); return 0; }
            return -1;
        }
    }
}
