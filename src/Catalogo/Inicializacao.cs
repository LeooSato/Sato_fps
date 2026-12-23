using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;

namespace Sato_fps
{
    public class ItemInicio
    {
        public string Nome, Comando, Origem, Exe, Editor;
        public Raiz RaizAprovacao;
        public string ChaveAprovacao;
        public bool Ligado;
        public bool Travado;        // anti-cheat e seguranca do Windows: o app nao desliga
        public string Aviso;        // "mantenha" e por que
        public string Id { get { return "inicio:" + Origem + ":" + Nome; } }
        public string Exibicao { get { return Nome.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? Nome.Substring(0, Nome.Length - 4) : Nome; } }
        public string OrigemTexto
        {
            get
            {
                switch (Origem)
                {
                    case "usuario": return "Registro (só sua conta)";
                    case "maquina": return "Registro (todas as contas)";
                    case "maquina32": return "Registro 32 bits (todas as contas)";
                    case "pasta-usuario": return "Pasta Inicializar (sua conta)";
                    default: return "Pasta Inicializar (todas as contas)";
                }
            }
        }
    }

    // Programas que abrem com o Windows. Liga e desliga pelo mesmo registro que o
    // Gerenciador de Tarefas usa (StartupApproved), entao da para desfazer por la tambem.
    public static class Inicializacao
    {
        const string Aprovados = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        static readonly string[] AntiCheat = { "vgtray", "vanguard", "faceit", "easyanticheat", "battleye", "eseaclient", "gamersclub", "gamers club", "riot vanguard" };
        static readonly string[] Seguranca = { "securityhealth", "windowsdefender", "msmpeng" };
        static readonly string[] Drivers = { "rtkaud", "realtek", "rthdvcpl", "nahimic", "waves", "maxxaudio", "dolby", "syntp", "etdctrl", "elan", "igfx", "amdnoisesuppression" };

        public static List<ItemInicio> Lista()
        {
            var lista = new List<ItemInicio>();
            DoRegistro(lista, Raiz.HKCU, @"Software\Microsoft\Windows\CurrentVersion\Run", "usuario", Raiz.HKCU, "Run");
            DoRegistro(lista, Raiz.HKLM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "maquina", Raiz.HKLM, "Run");
            DoRegistro(lista, Raiz.HKLM, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "maquina32", Raiz.HKLM, "Run32");
            DaPasta(lista, Environment.GetFolderPath(Environment.SpecialFolder.Startup), "pasta-usuario", Raiz.HKCU);
            DaPasta(lista, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "pasta-comum", Raiz.HKLM);
            foreach (ItemInicio i in lista) Classifica(i);
            return lista.OrderBy(i => i.Travado ? 1 : 0).ThenBy(i => i.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void DoRegistro(List<ItemInicio> lista, Raiz raiz, string caminho, string origem, Raiz raizAprov, string subAprov)
        {
            foreach (string nome in Registro.Nomes(raiz, caminho))
            {
                if (nome.Length == 0) continue;
                var i = new ItemInicio();
                i.Nome = nome; i.Origem = origem;
                i.Comando = Registro.LeTexto(raiz, caminho, nome) ?? "";
                i.Exe = Servicos.CaminhoExe(i.Comando);
                i.RaizAprovacao = raizAprov; i.ChaveAprovacao = Aprovados + subAprov;
                i.Ligado = Ligado(Registro.Le(raizAprov, i.ChaveAprovacao, nome) as byte[]);
                lista.Add(i);
            }
        }

        static void DaPasta(List<ItemInicio> lista, string pasta, string origem, Raiz raizAprov)
        {
            if (string.IsNullOrEmpty(pasta) || !Directory.Exists(pasta)) return;
            foreach (string arq in Directory.GetFiles(pasta))
            {
                string nome = Path.GetFileName(arq);
                if (nome.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                var i = new ItemInicio();
                i.Nome = nome; i.Origem = origem;
                i.Comando = arq;
                i.Exe = arq.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? DestinoAtalho(arq) : arq;
                i.RaizAprovacao = raizAprov; i.ChaveAprovacao = Aprovados + "StartupFolder";
                i.Ligado = Ligado(Registro.Le(raizAprov, i.ChaveAprovacao, nome) as byte[]);
                lista.Add(i);
            }
        }

        // Sem valor = ligado. Bit 0 do primeiro byte ligado = desligado (02/06 ligado, 03/07 desligado).
        public static bool Ligado(byte[] b) { return b == null || b.Length == 0 || (b[0] & 1) == 0; }

        static string DestinoAtalho(string lnk)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(t);
                object atalho = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                return atalho.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, atalho, null) as string;
            }
            catch { return null; }
        }

        static bool Tem(string texto, string[] padroes)
        {
            string t = (texto ?? "").ToLowerInvariant();
            return padroes.Any(p => t.Contains(p));
        }

        static void Classifica(ItemInicio i)
        {
            string tudo = i.Nome + " " + i.Comando + " " + i.Exe;
            try
            {
                if (!string.IsNullOrEmpty(i.Exe) && File.Exists(i.Exe))
                {
                    var v = FileVersionInfo.GetVersionInfo(i.Exe);
                    i.Editor = string.IsNullOrWhiteSpace(v.CompanyName) ? null : v.CompanyName.Trim();
                    tudo += " " + v.FileDescription + " " + v.ProductName;
                }
            }
            catch { }
            if (Tem(tudo, AntiCheat)) { i.Travado = true; i.Aviso = "Anti-cheat: precisa abrir com o Windows"; }
            else if (Tem(tudo, Seguranca)) { i.Travado = true; i.Aviso = "Segurança do Windows"; }
            else if (Tem(tudo, Drivers)) i.Aviso = "Driver de som, vídeo ou touchpad: melhor manter";
        }

        public static Ajuste Ajuste(ItemInicio item, bool ligar)
        {
            var a = new Ajuste();
            a.Id = item.Id; a.Titulo = "Inicialização: " + item.Nome; a.Secao = "inicializacao"; a.Icone = Icones.Ligar;
            a.CriaOps = () => new List<Op> { new OpInicio(item.RaizAprovacao, item.ChaveAprovacao, item.Nome, ligar) };
            a.NaoSeAplica = () => item.Travado && !ligar ? "o app não desliga " + item.Aviso.ToLowerInvariant() : null;
            return a;
        }

        // Clique no interruptor: se o app ja mudou este item, volta ao original; senao muda
        public static Resultado Alterna(ItemInicio item)
        {
            var a = Ajuste(item, !item.Ligado);
            return Backup.Tem(item.Id) ? a.Desfazer() : a.Aplicar();
        }
    }

    public class OpInicio : OpRegistro
    {
        public bool Ligar;

        public OpInicio(Raiz raiz, string caminho, string nome, bool ligar)
            : base(raiz, caminho, nome, null, RegistryValueKind.Binary, null)
        {
            Ligar = ligar;
        }

        public override string Descricao { get { return Nome + (Ligar ? " abre com o Windows" : " não abre com o Windows"); } }

        public override bool NoAlvo() { return Inicializacao.Ligado(Registro.Le(Raiz, Caminho, Nome) as byte[]) == Ligar; }

        public override void Aplica(Original original)
        {
            var b = new byte[12];
            if (Ligar) b[0] = 2;
            else
            {
                b[0] = 3;
                BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(b, 4);
            }
            Registro.Grava(Raiz, Caminho, Nome, b, RegistryValueKind.Binary);
        }
    }
}
