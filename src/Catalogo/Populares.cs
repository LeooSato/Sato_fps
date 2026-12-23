using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace Sato_fps
{
    // Ajustes que circulam em guias e otimizadores. Entram marcados, porque a maioria
    // nao tem efeito medido em jogos atuais (ou so tem em casos especificos).
    public static partial class Catalogo
    {
        const string Multimidia = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        const string Interfaces = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";

        static int? bitlocker;
        static int BitLockerCache() { if (!bitlocker.HasValue) bitlocker = Sistema.BitLocker(); return bitlocker.Value; }

        // Placas de rede com endereco IP (as que estao em uso)
        public static List<string> InterfacesComIp()
        {
            var lista = new List<string>();
            foreach (string id in Registro.Subchaves(Raiz.HKLM, Interfaces))
            {
                string k = Interfaces + "\\" + id;
                string dhcp = Registro.LeTexto(Raiz.HKLM, k, "DhcpIPAddress");
                var fixos = Registro.Le(Raiz.HKLM, k, "IPAddress") as string[];
                bool temIp = (!string.IsNullOrEmpty(dhcp) && dhcp != "0.0.0.0") ||
                             (fixos != null && fixos.Any(ip => !string.IsNullOrEmpty(ip) && ip != "0.0.0.0"));
                if (temIp) lista.Add(id);
            }
            return lista;
        }

        const string ClasseRede = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
        // *EEE e a economia padrao (IEEE 802.3az); os outros sao da Realtek. Todos: 0 = desligado.
        static readonly string[] EconomiaRede = { "*EEE", "EnableGreenEthernet", "PowerSavingMode", "GigaLite" };

        // Placas de rede com cabo, de verdade (nem Wi-Fi nem virtuais): chave no registro e identificador
        static List<KeyValuePair<string, string>> PlacasComCabo()
        {
            var l = new List<KeyValuePair<string, string>>();
            foreach (string sub in Registro.Subchaves(Raiz.HKLM, ClasseRede))
            {
                string k = ClasseRede + "\\" + sub, id = Registro.LeTexto(Raiz.HKLM, k, "NetCfgInstanceId");
                int? tipo = Registro.LeInt(Raiz.HKLM, k, "*IfType"), marcas = Registro.LeInt(Raiz.HKLM, k, "Characteristics");
                if (id != null && tipo == 6 && marcas.HasValue && (marcas.Value & 4) != 0) l.Add(new KeyValuePair<string, string>(k, id));      // 4 = NCF_PHYSICAL
            }
            return l;
        }

        // So opcoes que a placa ja tem no registro e que aceitam "0"
        static List<Op> OpsEconomiaRede()
        {
            var ops = new List<Op>();
            foreach (var placa in PlacasComCabo())
                foreach (string nome in EconomiaRede)
                {
                    object dado; RegistryValueKind tipo;
                    if (!Registro.Le(Raiz.HKLM, placa.Key, nome, out dado, out tipo)) continue;
                    string[] aceita = Registro.Nomes(Raiz.HKLM, placa.Key + @"\Ndi\Params\" + nome + @"\Enum");
                    if (aceita.Length > 0 && !aceita.Contains("0")) continue;
                    ops.Add(tipo == RegistryValueKind.DWord ? Hklm(placa.Key, nome, 0, null) : OpRegistro.Texto(Raiz.HKLM, placa.Key, nome, "0", null));
                }
            return ops;
        }

        // O driver so le as opcoes quando a placa reinicia. Se nao der, valem no proximo boot.
        static void ReiniciaRede()
        {
            if (Sistema.Simulado) return;
            foreach (var placa in PlacasComCabo())
            {
                if (!EconomiaRede.Any(n => Registro.Le(Raiz.HKLM, placa.Key, n) != null)) continue;
                string erro = Sistema.ReiniciaPlacaDeRede(placa.Value);
                if (erro == null) continue;
                Log.Escreve("rede", "reiniciar a placa", erro);
                Backup.MarcaReinicio("rede-economia", "Economia de energia da placa de rede");
                Backup.Salva();
            }
        }

        static List<Ajuste> MontaPopulares()
        {
            var l = new List<Ajuste>();
            Ajuste a;

            a = Novo("nagle", "Algoritmo de Nagle desligado", Populares, Icones.Rede);
            a.Descricao = "Faz a placa de rede mandar pacotes TCP pequenos na hora, sem juntar.";
            a.Nota = "O CS2 e a maioria dos jogos online usam UDP, onde isso não muda nada.";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Sem efeito comprovado";
            a.PedeReinicio = true;
            a.CriaOps = () =>
            {
                var ops = new List<Op>();
                foreach (string id in InterfacesComIp())
                {
                    ops.Add(Hklm(Interfaces + "\\" + id, "TcpAckFrequency", 1, null));
                    ops.Add(Hklm(Interfaces + "\\" + id, "TCPNoDelay", 1, null));
                }
                return ops;
            };
            a.NaoSeAplica = () => InterfacesComIp().Count > 0 ? null : "nenhuma placa de rede conectada";
            l.Add(a);

            a = Novo("rede-multimidia", "Rede e resposta multimídia", Populares, Icones.Velocidade);
            a.Descricao = "Tira o limite de rede durante áudio e vídeo e reserva menos processador para tarefas de fundo.";
            a.Nota = "Valores: NetworkThrottlingIndex sem limite e SystemResponsiveness 10 (o mínimo que o Windows aceita).";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Sem efeito comprovado";
            a.CriaOps = () => Lista(
                Hklm(Multimidia, "NetworkThrottlingIndex", 0xFFFFFFFF, 10),
                Hklm(Multimidia, "SystemResponsiveness", 10, 20));
            l.Add(a);

            a = Novo("mmcss-jogos", "Prioridade de jogos (MMCSS)", Populares, Icones.Equalizador);
            a.Descricao = "Sobe a prioridade da tarefa \"Games\" do agendador multimídia do Windows.";
            a.Nota = "Só vale para jogos que se registram nessa tarefa, e são poucos.";
            a.Efeitos = new[] { "Mais FPS" }; a.Prova = "Sem efeito comprovado";
            a.CriaOps = () =>
            {
                string k = Multimidia + @"\Tasks\Games";
                return Lista(
                    Hklm(k, "GPU Priority", 8, 8),
                    Hklm(k, "Priority", 6, 2),
                    OpRegistro.Texto(Raiz.HKLM, k, "Scheduling Category", "High", "Medium"),
                    OpRegistro.Texto(Raiz.HKLM, k, "SFIO Priority", "High", "Normal"));
            };
            l.Add(a);

            a = Novo("cs2-prioridade", "CS2 sempre em prioridade alta", Populares, Icones.Jogo);
            a.Descricao = "O Windows abre o cs2.exe já com prioridade alta de processador.";
            a.Nota = "Pode atrapalhar som, voz e o Discord quando o processador está no limite.";
            a.Efeitos = new[] { "Mais FPS" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(Hklm(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\cs2.exe\PerfOptions", "CpuPriorityClass", 3, null));
            l.Add(a);

            a = Novo("win32-prioridade", "Win32PrioritySeparation", Populares, Icones.Relogio);
            a.Descricao = "Muda como o Windows divide o tempo do processador: fatias curtas e mais tempo para o programa em primeiro plano (0x26).";
            a.Nota = "O padrão do Windows já favorece o programa em primeiro plano.";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Sem efeito comprovado";
            a.CriaOps = () => Lista(Hklm(@"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 0x26, 2));
            l.Add(a);

            a = Novo("timer-global", "Resolução de timer global", Populares, Icones.Relogio);
            a.Descricao = "Volta o comportamento antigo do Windows: quando um programa pede um timer mais preciso, vale para todos.";
            a.Nota = "Ajuda em poucos jogos antigos. Aumenta um pouco o consumo de energia.";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Efeito pequeno";
            a.PedeReinicio = true;
            a.CriaOps = () => Lista(Hklm(@"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests", 1, 0));
            a.NaoSeAplica = () => Sistema.Win11 ? null : "só existe no Windows 11";
            l.Add(a);

            a = Novo("dynamic-tick", "Dynamic tick desligado", Populares, Icones.Relogio);
            a.Descricao = "Faz o relógio do Windows bater sempre no mesmo ritmo, sem pausas para economizar energia (bcdedit).";
            a.Nota = "Muda a configuração de boot. Não aparece com o BitLocker ligado, que pediria a chave de recuperação.";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Sem efeito comprovado";
            a.PedeReinicio = true;
            a.CriaOps = () => Lista(new OpBcd("disabledynamictick", "yes"));
            a.NaoSeAplica = () =>
            {
                if (!Sistema.Simulado && !Sistema.EhAdmin) return "abra como administrador para conferir";
                int b = BitLockerCache();
                if (b == 1) return "o BitLocker está ligado";
                if (b < 0) return "não deu para conferir o BitLocker";
                return null;
            };
            l.Add(a);

            a = Novo("msi-gpu", "MSI Mode da placa de vídeo", Populares, Icones.Chip);
            a.Descricao = "A placa de vídeo passa a avisar o processador por mensagens (MSI), em vez da linha de interrupção antiga.";
            a.Nota = "Quase toda placa atual já usa. Aqui aparece \"Já estava assim\" quando é o caso.";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Sem efeito comprovado";
            a.PedeReinicio = true;
            a.CriaOps = () =>
            {
                var ops = new List<Op>();
                foreach (InfoGpu g in Hardware.Gpus())
                    ops.Add(Hklm(@"SYSTEM\CurrentControlSet\Enum\" + g.PnpId + @"\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties", "MSISupported", 1, 0));
                return ops;
            };
            a.NaoSeAplica = () => Hardware.Gpus().Count > 0 ? null : "nenhuma placa de vídeo encontrada";
            l.Add(a);

            a = Novo("fse", "Otimizações de tela cheia desligadas", Populares, Icones.Monitor);
            a.Descricao = "Força a tela cheia exclusiva antiga, sem a camada do Windows por cima.";
            a.Nota = "No Windows atual a camada costuma ser igual ou melhor. Alt-Tab fica mais lento e sobreposições podem sumir.";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Pode piorar";
            a.CriaOps = () => Lista(
                Hkcu(GameConfig, "GameDVR_FSEBehaviorMode", 2, null),
                Hkcu(GameConfig, "GameDVR_HonorUserFSEBehaviorMode", 1, 0),
                Hkcu(GameConfig, "GameDVR_FSEBehavior", 2, null),
                Hkcu(GameConfig, "GameDVR_DXGIHonorFSEWindowsCompatible", 1, 0),
                Hkcu(GameConfig, "GameDVR_EFSEFeatureFlags", 0, 0));
            l.Add(a);

            a = Novo("menus-rapidos", "Menus mais rápidos", Populares, Icones.Raio);
            a.Descricao = "Submenus abrem na hora, sem a espera de 0,4 segundo.";
            a.Nota = "Só muda a sensação no Windows.";
            a.Efeitos = new[] { "Só visual" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(OpRegistro.Texto(Raiz.HKCU, @"Control Panel\Desktop", "MenuShowDelay", "0", "400"));
            a.DepoisDeMudar = () =>
            {
                int ms;
                if (!int.TryParse(Registro.LeTexto(Raiz.HKCU, @"Control Panel\Desktop", "MenuShowDelay") ?? "400", out ms)) ms = 400;
                Spi.DefineAtrasoMenu(ms);
            };
            l.Add(a);

            a = Novo("pesquisa", "Pesquisa do Windows desligada", Populares, Icones.Busca);
            a.Descricao = "Desativa o serviço que indexa os arquivos do PC (WSearch).";
            a.Nota = "A busca do Iniciar e do Explorador fica bem mais lenta para achar arquivos. O Outlook pode parar de buscar e-mails.";
            a.Efeitos = new[] { "Menos coisa rodando" }; a.Prova = "Efeito pequeno";
            a.Confirmar = "A busca do Iniciar e do Explorador vai ficar lenta para achar arquivos. Desativar mesmo assim?";
            a.CriaOps = () => Lista(new OpServico("WSearch", "Disabled"));
            a.NaoSeAplica = () => Servicos.Existe("WSearch") ? null : "a Pesquisa do Windows não está instalada";
            l.Add(a);

            a = Novo("sysmain", "SysMain (Superfetch) desligado", Populares, Icones.Chip);
            a.Descricao = "Desativa o serviço que pré-carrega na memória os programas que você mais usa.";
            a.Nota = "Em SSD a diferença é pequena. Em HD, os programas podem demorar mais para abrir.";
            a.Efeitos = new[] { "Menos coisa rodando" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(new OpServico("SysMain", "Disabled"));
            a.NaoSeAplica = () => Servicos.Existe("SysMain") ? null : "o SysMain não existe neste Windows";
            l.Add(a);

            a = Novo("rede-economia", "Economia de energia da placa de rede", Populares, Icones.Rede);
            a.Descricao = "Desliga as opções em que a placa de rede com cabo dorme ou baixa a força para gastar menos energia.";
            a.Nota = "Não encontramos medição séria de ganho em jogos. Vale tentar se a internet do cabo cai ou engasga do nada. A rede cai por alguns segundos ao aplicar e ao desfazer.";
            a.Efeitos = new[] { "Menos atraso", "Estabilidade" }; a.Prova = "Sem efeito comprovado";
            a.Confirmar = "A internet cai por alguns segundos enquanto a placa de rede reinicia. Não aplique no meio de uma partida, de uma chamada ou de um download.";
            a.CriaOps = OpsEconomiaRede;
            a.NaoSeAplica = () => OpsEconomiaRede().Count > 0 ? null : "a placa de rede não tem essas opções";
            a.DepoisDeMudar = ReiniciaRede;
            l.Add(a);

            a = Novo("mpo", "MPO desligado", Populares, Icones.Monitor);
            a.Descricao = "Desliga as camadas que a placa de vídeo usa para montar a imagem (MPO). É para quem tem tela piscando ou preta por um instante.";
            a.Nota = "Se a sua tela não pisca, deixe como está. A Microsoft não documenta este ajuste, e no Windows 11 24H2 ou mais novo há relatos de que ele nem sempre funciona.";
            a.Efeitos = new[] { "Estabilidade" }; a.Prova = "Pode piorar";
            a.PedeReinicio = true;
            a.Confirmar = "Só vale a pena se a tela pisca ou fica preta por um instante. Jogos em janela ou sem borda podem ficar com mais atraso, e há relato de jogo que fecha sozinho.";
            a.CriaOps = () =>
            {
                var ops = Lista(Hklm(@"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5, 0));
                // 24H2 ou mais novo: ha relatos de que so o valor de cima ja nao basta
                if (Sistema.Build >= 26100) ops.Add(Hklm(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "DisableOverlays", 1, 0));
                return ops;
            };
            l.Add(a);

            return l;
        }
    }
}
