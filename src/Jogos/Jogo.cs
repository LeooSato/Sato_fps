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
        public string Cliente;          // LoL: o cliente segura a sessao entre uma partida e outra
        public string ProdutoRiot;      // para abrir pelo Riot Client
        public string IdBiblioteca;
        public bool MedeComLog;         // CS2: o proprio jogo escreve o FPS (-con_logfile); os outros usam o medidor do Windows
        public bool AnotaSozinho;       // LoL: o jogo ja guarda o FPS de cada partida

        public static readonly Jogo Cs2 = new Jogo
        {
            Id = "cs2", Nome = "CS2", Processo = "cs2", Launcher = "Steam", MedeComLog = true, IdBiblioteca = "steam-730",
            Travados = new[] { "steam", "steamwebhelper", "steamservice", "gameoverlayui", "gameoverlayui64", "cs2" }
        };

        public static readonly Jogo Valorant = new Jogo
        {
            Id = "valorant", Nome = "Valorant", Processo = Sato_fps.Valorant.Processo, Launcher = "Riot Client",
            ProdutoRiot = "valorant", IdBiblioteca = "riot-valorant",
            // sem o Riot Client o Valorant cai; o Vanguard (vgc, vgtray) ja e protegido para todos os jogos
            Travados = new[] { "Riot*", "RiotClient*", "VALORANT*" }
        };

        public static readonly Jogo Lol = new Jogo
        {
            Id = "lol", Nome = "LoL", Processo = Sato_fps.Lol.Processo, Launcher = "Riot Client",
            Cliente = "LeagueClient", ProdutoRiot = "league_of_legends", IdBiblioteca = "riot-league_of_legends", AnotaSozinho = true,
            Travados = new[] { "Riot*", "RiotClient*", "LeagueClient*", "League of Legends*" }
        };

        public static readonly Jogo[] Todos = { Cs2, Valorant, Lol };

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

        // O jogo ou, no LoL, o cliente dele
        public bool Aberto()
        {
            return Rodando() || (Cliente != null && OpIni.AlgumAberto(Cliente));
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
            if (this == Lol) return Sato_fps.Lol.Acha().Instalado;
            return false;
        }

        // Riot Client deste PC, para abrir o Valorant e o LoL (null = nao achou)
        public string ClienteRiot()
        {
            return ProdutoRiot == null ? null : this == Lol ? Sato_fps.Lol.Acha().RiotClient : Sato_fps.Valorant.Acha().RiotClient;
        }
    }
}
