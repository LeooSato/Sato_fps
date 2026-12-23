using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Sato_fps
{
    // Planos de energia pela API do Windows (a mesma que o powercfg usa)
    public static class Energia
    {
        public static readonly Guid Maximo = new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61");        // Desempenho Maximo (modelo escondido)
        public static readonly Guid AltoDesempenho = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        public static readonly Guid Equilibrado = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");

        // ---- simulacao ----
        static Guid simAtivo = Equilibrado;
        static Dictionary<Guid, string> simPlanos = new Dictionary<Guid, string>();
        public static void Simula(Guid ativo, Dictionary<Guid, string> planos) { simAtivo = ativo; simPlanos = planos; }

        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr raiz, out IntPtr guid);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr raiz, ref Guid guid);
        [DllImport("powrprof.dll")] static extern uint PowerDuplicateScheme(IntPtr raiz, ref Guid origem, ref IntPtr destino);
        [DllImport("powrprof.dll")] static extern uint PowerDeleteScheme(IntPtr raiz, ref Guid guid);
        [DllImport("powrprof.dll")] static extern uint PowerReadFriendlyName(IntPtr raiz, ref Guid esquema, IntPtr sub, IntPtr ajuste, IntPtr buffer, ref uint tamanho);
        [DllImport("powrprof.dll")] static extern uint PowerEnumerate(IntPtr raiz, IntPtr esquema, IntPtr sub, uint nivel, uint indice, byte[] buffer, ref uint tamanho);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        public static Guid Ativo()
        {
            if (Sistema.Simulado) return simAtivo;
            IntPtr p;
            uint rc = PowerGetActiveScheme(IntPtr.Zero, out p);
            if (rc != 0) throw new Win32Exception((int)rc);
            try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); }
            finally { LocalFree(p); }
        }

        public static void Ativa(Guid g)
        {
            if (Sistema.Simulado) { simAtivo = g; return; }
            uint rc = PowerSetActiveScheme(IntPtr.Zero, ref g);
            if (rc != 0) throw new Win32Exception((int)rc);
        }

        public static Guid Duplica(Guid origem)
        {
            if (Sistema.Simulado)
            {
                Guid n = Guid.NewGuid();
                simPlanos[n] = Nome(origem) ?? "Desempenho Máximo";
                return n;
            }
            IntPtr destino = IntPtr.Zero;
            uint rc = PowerDuplicateScheme(IntPtr.Zero, ref origem, ref destino);
            if (rc != 0) throw new Win32Exception((int)rc);
            try { return (Guid)Marshal.PtrToStructure(destino, typeof(Guid)); }
            finally { LocalFree(destino); }
        }

        public static void Apaga(Guid g)
        {
            if (Sistema.Simulado) { simPlanos.Remove(g); return; }
            uint rc = PowerDeleteScheme(IntPtr.Zero, ref g);
            if (rc != 0) throw new Win32Exception((int)rc);
        }

        // Nome do plano como aparece no Painel de Controle; null se nao existe
        public static string Nome(Guid g)
        {
            if (Sistema.Simulado)
            {
                string n;
                if (simPlanos.TryGetValue(g, out n)) return n;
                return g == Maximo ? "Desempenho Máximo" : null;
            }
            uint tam = 0;
            uint rc = PowerReadFriendlyName(IntPtr.Zero, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref tam);
            if (rc != 0 || tam == 0) return null;
            IntPtr buf = Marshal.AllocHGlobal((int)tam);
            try
            {
                rc = PowerReadFriendlyName(IntPtr.Zero, ref g, IntPtr.Zero, IntPtr.Zero, buf, ref tam);
                return rc == 0 ? Marshal.PtrToStringUni(buf) : null;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        public static bool Existe(Guid g)
        {
            foreach (Guid p in Planos()) if (p == g) return true;
            return false;
        }

        public static List<Guid> Planos()
        {
            var lista = new List<Guid>();
            if (Sistema.Simulado) { lista.AddRange(simPlanos.Keys); return lista; }
            for (uint i = 0; ; i++)
            {
                var buf = new byte[16];
                uint tam = 16;
                uint rc = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16 /* ACCESS_SCHEME */, i, buf, ref tam);
                if (rc != 0) break;
                lista.Add(new Guid(buf));
            }
            return lista;
        }

        static string nomeMaximo;
        // O plano criado a partir do modelo tem o mesmo nome dele ("Desempenho Máximo" / "Ultimate Performance")
        public static bool EhMaximo(Guid g)
        {
            if (g == Maximo) return true;
            string n = Nome(g);
            if (n == null) return false;
            if (nomeMaximo == null) nomeMaximo = Nome(Maximo) ?? "";
            return (nomeMaximo.Length > 0 && n == nomeMaximo) ||
                   n.Equals("Desempenho Máximo", StringComparison.OrdinalIgnoreCase) ||
                   n.Equals("Ultimate Performance", StringComparison.OrdinalIgnoreCase);
        }
    }
}
