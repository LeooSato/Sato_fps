using System;
using System.Diagnostics;

namespace Sato_fps
{
    // Jogos que tem painel e modo jogo no Sato_fps
    public class Jogo
    {
        public string Id, Nome;
        public string Processo;         // nome do processo do jogo, sem .exe
        public string[] Travados;       // nunca fecham no modo jogo deste jogo (launcher e o proprio jogo)
        public string Launcher;         // para os textos: "Steam", "Riot Client"
        public bool MedeComLog;         // CS2: o proprio jogo escreve o FPS (-con_logfile); os outros usam o medidor do Windows

        public static readonly Jogo Cs2 = new Jogo
        {
            Id = "cs2", Nome = "CS2", Processo = "cs2", Launcher = "Steam", MedeComLog = true,
            Travados = new[] { "steam", "steamwebhelper", "steamservice", "gameoverlayui", "gameoverlayui64", "cs2" }
        };

        public static readonly Jogo Valorant = new Jogo
        {
            Id = "valorant", Nome = "Valorant", Processo = Sato_fps.Valorant.Processo, Launcher = "Riot Client",
            // sem o Riot Client o Valorant cai; o Vanguard (vgc, vgtray) ja e protegido para todos os jogos
            Travados = new[] { "Riot*", "RiotClient*", "VALORANT*" }
        };

        public static readonly Jogo[] Todos = { Cs2, Valorant };

        public static Jogo Busca(string id)
        {
            foreach (Jogo j in Todos) if (string.Equals(j.Id, id, StringComparison.OrdinalIgnoreCase)) return j;
            return null;
        }

        public bool Rodando()
        {
            Process[] p = Process.GetProcessesByName(Processo);
            foreach (Process x in p) x.Dispose();
            return p.Length > 0;
        }

        public int Pid()
        {
            Process[] p = Process.GetProcessesByName(Processo);
            int pid = p.Length > 0 ? p[0].Id : 0;
            foreach (Process x in p) x.Dispose();
            return pid;
        }

        public bool Instalado()
        {
            if (this == Cs2) return Cs2Config.Acha().Instalado;
            if (this == Valorant) return Sato_fps.Valorant.Acha().Instalado;
            return false;
        }
    }
}
