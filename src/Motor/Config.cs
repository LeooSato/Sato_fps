using System;
using System.Collections.Generic;

namespace Sato_fps
{
    // Preferencias que o app lembra (config.json)
    public class Config
    {
        public List<string> Manter { get; set; }     // programas que a pessoa escolheu manter abertos no modo jogo
        public List<string> Fechar { get; set; }     // programas que a pessoa escolheu fechar
        public bool Agressivo { get; set; }
        public bool Religar { get; set; }
        public bool Medir { get; set; }
        public bool Oc { get; set; }
        public int OcEnergia { get; set; }           // -1 = maximo que o driver deixa; 0 = nao mexe
        public int OcMemoria { get; set; }           // MHz; 0 = nao mexe
        public int OcClock { get; set; }             // MHz; 0 = nao mexe
        public string UltimoPonto { get; set; }      // dia do ultimo ponto de restauracao criado pelo app
        public string Nota { get; set; }
        public bool VozBaixa { get; set; }           // Discord e TeamSpeak abaixo do jogo na prioridade
        public List<string> LimpezaMarcados { get; set; }   // itens marcados na limpeza (null = os de padrao)
        public string DriverVisto { get; set; }      // driver da placa na ultima vez: se mudar, a Inicio lembra dos shaders
        public bool Hard { get; set; }               // modo jogo: fecha todos os programas, sem escolher
        public bool HardManterVoz { get; set; }      // modo hard: Discord e TeamSpeak ficam
        public bool Atualizar { get; set; }          // procurar versao nova no GitHub (no maximo uma vez por dia)
        public string ConsultaAtualizacao { get; set; }     // dia da ultima consulta
        public string VersaoPulada { get; set; }     // "Pular esta versao"

        public Config()
        {
            Manter = new List<string>(); Fechar = new List<string>();
            Religar = true; OcEnergia = -1; VozBaixa = true; Atualizar = true;
        }

        static Config atual;
        public static Config Atual
        {
            get
            {
                if (atual == null)
                {
                    atual = (Dados.Pasta == null ? null : Dados.LeJson<Config>("config.json")) ?? new Config();
                    if (atual.Manter == null) atual.Manter = new List<string>();
                    if (atual.Fechar == null) atual.Fechar = new List<string>();
                }
                return atual;
            }
        }

        public static void Salva()
        {
            if (Dados.Pasta == null || (!Sistema.EhAdmin && !Sistema.Simulado)) return;
            try { Dados.GravaJson("config.json", Atual); } catch (Exception e) { Log.Escreve("config", "salvar", e.Message); }
        }

        public static void Esquece() { atual = null; }
    }
}
