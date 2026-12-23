using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Web.Script.Serialization;

namespace Sato_fps
{
    // Pasta %ProgramData%\Sato_fps. Como o app roda como administrador e desfaz o que esta
    // no originais.json, a pasta so pode ser alterada por administradores: senao um programa
    // comum poderia plantar "originais" e o app gravaria aquilo no registro com poder de admin.
    public static class Dados
    {
        public static string Pasta;
        public static bool Protegida;

        static readonly SecurityIdentifier Admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        static readonly SecurityIdentifier SistemaSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        static readonly SecurityIdentifier Usuarios = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        public static void Prepara(string pasta, bool proteger)
        {
            Pasta = pasta;
            if (!proteger) { Directory.CreateDirectory(pasta); return; }

            var seg = new DirectorySecurity();
            seg.SetAccessRuleProtection(true, false);
            var heranca = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            seg.AddAccessRule(new FileSystemAccessRule(Admins, FileSystemRights.FullControl, heranca, PropagationFlags.None, AccessControlType.Allow));
            seg.AddAccessRule(new FileSystemAccessRule(SistemaSid, FileSystemRights.FullControl, heranca, PropagationFlags.None, AccessControlType.Allow));
            seg.AddAccessRule(new FileSystemAccessRule(Usuarios, FileSystemRights.ReadAndExecute, heranca, PropagationFlags.None, AccessControlType.Allow));
            if (!Directory.Exists(pasta)) Directory.CreateDirectory(pasta, seg);
            else Directory.SetAccessControl(pasta, seg);
            try { var dono = new DirectorySecurity(); dono.SetOwner(Admins); Directory.SetAccessControl(pasta, dono); } catch { }

            // arquivo que nao foi criado por um administrador fica de fora
            foreach (string arq in Directory.GetFiles(pasta))
            {
                if (DonoConfiavel(arq)) continue;
                string aside = arq + ".suspeito-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                File.Move(arq, aside);
                Log.Escreve("seguranca", Path.GetFileName(arq), "arquivo criado por outra conta foi posto de lado: " + aside);
            }
            Protegida = true;
        }

        static bool DonoConfiavel(string arq)
        {
            try
            {
                var dono = File.GetAccessControl(arq).GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
                if (dono == null) return false;
                if (dono.Equals(Admins) || dono.Equals(SistemaSid)) return true;
                var eu = WindowsIdentity.GetCurrent().User;
                return Sistema.EhAdmin && dono.Equals(eu);
            }
            catch { return false; }
        }

        public static string Arquivo(string nome) { return Path.Combine(Pasta, nome); }

        static JavaScriptSerializer Json() { var j = new JavaScriptSerializer(); j.MaxJsonLength = 64 * 1024 * 1024; return j; }

        public static T LeJson<T>(string nome) where T : class
        {
            string arq = Arquivo(nome);
            if (!File.Exists(arq)) return null;
            try { return Json().Deserialize<T>(File.ReadAllText(arq, Encoding.UTF8)); }
            catch (Exception e)
            {
                // arquivo estragado: guarda uma copia e comeca do zero (sem apagar nada)
                try { File.Copy(arq, arq + ".estragado-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); } catch { }
                Log.Escreve("ler", nome, "arquivo com problema: " + e.Message);
                return null;
            }
        }

        public static void GravaJson(string nome, object dado)
        {
            string arq = Arquivo(nome), novo = arq + ".novo";
            File.WriteAllText(novo, Formata(Json().Serialize(dado)), new UTF8Encoding(false));
            if (File.Exists(arq)) File.Replace(novo, arq, null);
            else File.Move(novo, arq);
        }

        // JSON com quebra de linha, para dar para ler no Bloco de Notas
        static string Formata(string json)
        {
            var sb = new StringBuilder();
            int nivel = 0; bool texto = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (texto)
                {
                    sb.Append(c);
                    if (c == '\\') { sb.Append(json[++i]); continue; }
                    if (c == '"') texto = false;
                    continue;
                }
                switch (c)
                {
                    case '"': texto = true; sb.Append(c); break;
                    case '{': case '[': sb.Append(c).Append('\n').Append(' ', ++nivel * 2); break;
                    case '}': case ']': sb.Append('\n').Append(' ', --nivel * 2).Append(c); break;
                    case ',': sb.Append(c).Append('\n').Append(' ', nivel * 2); break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
    }

    public static class Log
    {
        static readonly object trava = new object();
        public static void Escreve(string acao, string item, string resultado)
        {
            try
            {
                if (Dados.Pasta == null) return;
                lock (trava)
                    File.AppendAllText(Dados.Arquivo("acoes.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " | " + acao + " | " + item + " | " + resultado + Environment.NewLine,
                        new UTF8Encoding(false));
            }
            catch { }
        }
    }

    public class Pendente
    {
        public string Id { get; set; }
        public string Titulo { get; set; }
        public string Quando { get; set; }
    }

    public class ArquivoBackup
    {
        public int Versao { get; set; }
        public long Proxima { get; set; }
        public List<Original> Itens { get; set; }
        public List<Pendente> Reinicio { get; set; }
        public ArquivoBackup() { Versao = 1; Proxima = 1; Itens = new List<Original>(); Reinicio = new List<Pendente>(); }
    }

    public static class Backup
    {
        public static readonly object Trava = new object();
        const string Nome = "originais.json";
        static ArquivoBackup dados;

        public static void Carrega()
        {
            lock (Trava)
            {
                dados = Dados.Pasta == null ? null : Dados.LeJson<ArquivoBackup>(Nome);
                if (dados == null) dados = new ArquivoBackup();
                if (dados.Itens == null) dados.Itens = new List<Original>();
                if (dados.Reinicio == null) dados.Reinicio = new List<Pendente>();
                long maior = dados.Itens.Count == 0 ? 0 : dados.Itens.Max(i => i.Ordem);
                if (dados.Proxima <= maior) dados.Proxima = maior + 1;
            }
        }

        static ArquivoBackup D { get { if (dados == null) Carrega(); return dados; } }

        public static void Salva() { lock (Trava) Dados.GravaJson(Nome, D); }

        public static Original Busca(string ajuste, string chave)
        {
            lock (Trava) return D.Itens.FirstOrDefault(i => i.Ajuste == ajuste && i.Chave() == chave);
        }

        public static List<Original> Do(string ajuste)
        {
            lock (Trava) return D.Itens.Where(i => i.Ajuste == ajuste).OrderByDescending(i => i.Ordem).ToList();
        }

        public static bool Tem(string ajuste) { lock (Trava) return D.Itens.Any(i => i.Ajuste == ajuste); }

        public static List<Original> Todos() { lock (Trava) return D.Itens.ToList(); }

        public static void Guarda(Original o)
        {
            lock (Trava)
            {
                o.Ordem = D.Proxima++;
                o.Quando = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
                D.Itens.Add(o);
            }
        }

        public static void Remove(Original o) { lock (Trava) D.Itens.Remove(o); }

        public static void MarcaReinicio(string id, string titulo)
        {
            lock (Trava)
            {
                D.Reinicio.RemoveAll(p => p.Id == id);
                var p2 = new Pendente();
                p2.Id = id; p2.Titulo = titulo; p2.Quando = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
                D.Reinicio.Add(p2);
            }
        }

        // Mudancas feitas depois do ultimo boot que so valem reiniciando
        public static List<Pendente> Pendentes()
        {
            lock (Trava)
            {
                DateTime boot = Sistema.Boot;
                return D.Reinicio.Where(p =>
                {
                    DateTime t;
                    return DateTime.TryParse(p.Quando, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) && t > boot;
                }).ToList();
            }
        }

        public static bool ReinicioPendente(string id) { return Pendentes().Any(p => p.Id == id); }
    }
}
