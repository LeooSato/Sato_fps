using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Win32;

namespace Sato_fps
{
    public enum Raiz { HKLM, HKCU }

    // Todo acesso ao registro passa por aqui. Nos testes, RaizTeste desvia tudo para
    // HKCU\Software\Sato_fps-Teste\..., entao nada do sistema de verdade e tocado.
    public static class Registro
    {
        public static string RaizTeste;

        static RegistryKey Base(Raiz r, out string prefixo)
        {
            if (RaizTeste != null)
            {
                prefixo = RaizTeste + "\\" + r + "\\";
                return RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            }
            prefixo = "";
            return RegistryKey.OpenBaseKey(r == Raiz.HKLM ? RegistryHive.LocalMachine : RegistryHive.CurrentUser,
                                           RegistryView.Registry64);
        }

        public static RegistryKey Abre(Raiz r, string caminho, bool escrever)
        {
            string p;
            using (RegistryKey b = Base(r, out p))
            {
                // para escrever, o erro de permissao tem que aparecer; para ler, chave sem acesso = ausente
                if (escrever) return b.OpenSubKey(p + caminho, true);
                try { return b.OpenSubKey(p + caminho, false); }
                catch (System.Security.SecurityException) { return null; }
                catch (UnauthorizedAccessException) { return null; }
            }
        }

        public static RegistryKey Cria(Raiz r, string caminho)
        {
            string p;
            using (RegistryKey b = Base(r, out p)) return b.CreateSubKey(p + caminho);
        }

        public static bool ChaveExiste(Raiz r, string caminho)
        {
            using (RegistryKey k = Abre(r, caminho, false)) return k != null;
        }

        // Le o valor; false se a chave ou o valor nao existem
        public static bool Le(Raiz r, string caminho, string nome, out object dado, out RegistryValueKind tipo)
        {
            dado = null; tipo = RegistryValueKind.Unknown;
            using (RegistryKey k = Abre(r, caminho, false))
            {
                if (k == null) return false;
                object v = k.GetValue(nome, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (v == null) return false;
                dado = v; tipo = k.GetValueKind(nome);
                return true;
            }
        }

        public static object Le(Raiz r, string caminho, string nome)
        {
            object d; RegistryValueKind t;
            return Le(r, caminho, nome, out d, out t) ? d : null;
        }

        public static int? LeInt(Raiz r, string caminho, string nome)
        {
            object d = Le(r, caminho, nome);
            if (d is int) return (int)d;
            if (d is long) return (int)(long)d;
            if (d is string) { int i; if (int.TryParse((string)d, out i)) return i; }
            return null;
        }

        public static string LeTexto(Raiz r, string caminho, string nome)
        {
            object d = Le(r, caminho, nome);
            return d == null ? null : Convert.ToString(d, CultureInfo.InvariantCulture);
        }

        public static void Grava(Raiz r, string caminho, string nome, object dado, RegistryValueKind tipo)
        {
            using (RegistryKey k = Cria(r, caminho))
            {
                if (tipo == RegistryValueKind.DWord && dado is long) dado = unchecked((int)(long)dado);
                if (tipo == RegistryValueKind.DWord && dado is uint) dado = unchecked((int)(uint)dado);
                k.SetValue(nome, dado, tipo);
            }
        }

        public static void Apaga(Raiz r, string caminho, string nome)
        {
            using (RegistryKey k = Abre(r, caminho, true))
                if (k != null) k.DeleteValue(nome, false);
        }

        // Chaves do caminho que ainda nao existem, da mais alta para a mais funda
        public static List<string> ChavesQueFaltam(Raiz r, string caminho)
        {
            var faltam = new List<string>();
            string[] partes = caminho.Split('\\');
            string atual = "";
            for (int i = 0; i < partes.Length; i++)
            {
                atual = i == 0 ? partes[0] : atual + "\\" + partes[i];
                if (!ChaveExiste(r, atual)) faltam.Add(atual);
            }
            return faltam;
        }

        // Apaga a chave so se ela ficou vazia (sem valores e sem subchaves)
        public static void ApagaChaveSeVazia(Raiz r, string caminho)
        {
            using (RegistryKey k = Abre(r, caminho, false))
            {
                if (k == null || k.ValueCount > 0 || k.SubKeyCount > 0) return;
            }
            int barra = caminho.LastIndexOf('\\');
            if (barra >= 0)
            {
                using (RegistryKey pai = Abre(r, caminho.Substring(0, barra), true))
                    if (pai != null) pai.DeleteSubKey(caminho.Substring(barra + 1), false);
                return;
            }
            if (RaizTeste == null) return;      // chave de primeiro nivel do Windows: nunca apaga
            string prefixo;
            using (RegistryKey b = Base(r, out prefixo))
            using (RegistryKey pai = b.OpenSubKey(prefixo.TrimEnd('\\'), true))
                if (pai != null) pai.DeleteSubKey(caminho, false);
        }

        public static string[] Subchaves(Raiz r, string caminho)
        {
            using (RegistryKey k = Abre(r, caminho, false)) return k == null ? new string[0] : k.GetSubKeyNames();
        }

        public static string[] Nomes(Raiz r, string caminho)
        {
            using (RegistryKey k = Abre(r, caminho, false)) return k == null ? new string[0] : k.GetValueNames();
        }

        // ---- conversao para texto (usado no backup) ----------------------------
        public static string ParaTexto(object dado, RegistryValueKind tipo)
        {
            if (dado == null) return null;
            switch (tipo)
            {
                case RegistryValueKind.DWord: return unchecked((uint)Convert.ToInt32(dado)).ToString(CultureInfo.InvariantCulture);
                case RegistryValueKind.QWord: return unchecked((ulong)Convert.ToInt64(dado)).ToString(CultureInfo.InvariantCulture);
                case RegistryValueKind.Binary: return Convert.ToBase64String((byte[])dado);
                case RegistryValueKind.MultiString: return string.Join("\0", (string[])dado);
                default: return Convert.ToString(dado, CultureInfo.InvariantCulture);
            }
        }

        public static object DeTexto(string texto, RegistryValueKind tipo)
        {
            switch (tipo)
            {
                case RegistryValueKind.DWord: return unchecked((int)uint.Parse(texto, CultureInfo.InvariantCulture));
                case RegistryValueKind.QWord: return unchecked((long)ulong.Parse(texto, CultureInfo.InvariantCulture));
                case RegistryValueKind.Binary: return Convert.FromBase64String(texto);
                case RegistryValueKind.MultiString: return texto.Length == 0 ? new string[0] : texto.Split('\0');
                default: return texto;
            }
        }

        // Compara dois valores do registro pelo conteudo
        public static bool Igual(object a, object b)
        {
            if (a == null || b == null) return a == null && b == null;
            if (a is byte[] && b is byte[])
            {
                byte[] x = (byte[])a, y = (byte[])b;
                if (x.Length != y.Length) return false;
                for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
                return true;
            }
            if (a is string[] && b is string[]) return string.Join("\0", (string[])a) == string.Join("\0", (string[])b);
            if (EhNumero(a) && EhNumero(b))
                return unchecked((ulong)Convert.ToInt64(a)) == unchecked((ulong)Convert.ToInt64(b)) ||
                       unchecked((uint)Convert.ToInt64(a)) == unchecked((uint)Convert.ToInt64(b));
            return string.Equals(Convert.ToString(a, CultureInfo.InvariantCulture),
                                 Convert.ToString(b, CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }

        static bool EhNumero(object o) { return o is int || o is long || o is uint || o is ulong || o is short; }
    }
}
