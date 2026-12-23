<p align="center"><img src="icone.png" width="96" alt=""></p>

# Sato_fps

Otimizador de Windows para jogos que **mostra o que funciona e o que não funciona**. Um `.exe` só, em português, sem instalar nada.

![Página de ajustes, com o efeito esperado e a prova de cada um](docs/ajustes.png)

## Baixar

Pegue o **Sato_fps.zip** na [última versão](../../releases/latest), extraia e abra. O Windows pede permissão de administrador; sem ela, o app abre só para ver.

O app não tem certificado pago, então o SmartScreen pode avisar que não conhece o arquivo: clique em "Mais informações" e "Executar assim mesmo". Se preferir, [compile você mesmo](#compilar): leva alguns segundos e não precisa instalar nada.

Funciona no Windows 10 22H2 e no Windows 11, 64 bits, com placa AMD, NVIDIA ou Intel. O autor testa em um PC com Windows 11 e placa AMD.

## O que ele faz

| | |
|---|---|
| **Modo hard** | Fecha todos os programas e deixa só o jogo, o launcher e o anti-cheat. Cada jogo pode ter um atalho na área de trabalho |
| **Jogos** | Acha os jogos da Steam, Riot, Epic, EA, GOG e Xbox. CS2, Valorant e League of Legends têm painel próprio |
| **Config de um pro no CS2** | Cole o link do ProSettings, o nome do pro ou um código de mira e veja a sua config ao lado da do pro: mira, resolução, vídeo, posição da arma, radar e sensibilidade no seu DPI. Você marca o que quer e volta para a sua quando quiser |
| **Medir FPS** | Média, 1% low e engasgos de qualquer jogo em DirectX 9 a 12, com o gráfico da partida, sensores e o que mais usou o PC na hora dos engasgos |
| **Laboratório** | Mede antes e depois de um ajuste e diz se melhorou, piorou ou deu na mesma no **seu** PC |
| **Ajustes** | Cada cartão diz o que esperar, com o selo "Comprovado", "Efeito pequeno", "Sem efeito comprovado" ou "Pode piorar". Todos têm Desfazer |
| **Saúde do PC** | Quedas, driver, disco, memória, rede e um teste de travadinhas. Só leitura |
| **Limpeza** | Temporários, shaders, restos de driver, caches da Steam, do Discord e dos navegadores |

**O Laboratório** (números de exemplo, não é um resultado medido):

![Resultado de um teste no Laboratório, com dados de exemplo](docs/laboratorio.png)

**Uma partida medida** (também de exemplo):

![Gráfico do tempo de quadro de uma partida de exemplo](docs/partida.png)

## O que ele não faz

- Não desliga Integridade da Memória, TPM, Secure Boot, Defender, Firewall, SmartScreen nem UAC. FACEIT e Vanguard exigem parte disso, e nenhum compensa.
- Não mexe em anti-cheat, não injeta nada em jogos e não instala driver.
- Não abre com o Windows e não fica rodando em segundo plano, fora as medições que você ligar.
- Não envia nada do seu PC. A internet serve só para duas coisas: ver, no máximo uma vez por dia, se há versão nova aqui no GitHub (dá para desligar em Ajuda) e abrir a página do pro que você pedir na tela do CS2.

## Desfazer

Cada cartão tem o seu Desfazer, e a página Restaurar desfaz tudo. Sem abrir a janela, até no Modo de Segurança, num Prompt de Comando como administrador:

```
Sato_fps.exe --desfazer-tudo
```

O valor de antes de cada ajuste fica em `C:\ProgramData\Sato_fps`, e o app cria um ponto de restauração antes da primeira mudança do dia.

## Compilar

Usa o compilador que já vem no Windows (.NET Framework 4.8):

```powershell
.\compilar.ps1 -Testes
```

O programa sai em `saida\`. Os testes rodam sem administrador e não mudam nada no PC: o registro vai para uma chave de teste, e serviços, energia e boot são simulados.

| Pasta | O que tem |
|---|---|
| `src/` | o motor, sem nada de tela: catálogo de ajustes, desfazer, medidor, jogos |
| `ui/` | as telas, em WPF |
| `testes/` | os testes |
| `design/` | cores, fontes e componentes |

## Atualizações assinadas

Cada versão publicada leva uma lista assinada com uma chave RSA que não está no repositório. O app só aceita atualização com essa assinatura, com o tamanho e o SHA-256 certos e mais nova do que a instalada. Se a versão nova não abrir, a anterior volta sozinha.

## Créditos

- A config dos pros vem da página de cada um no [ProSettings.net](https://prosettings.net/), aberta só quando você pede. O app não traz nem guarda uma lista de pros, e não tem ligação com o site.
- O formato do código de mira do CS2 foi documentado pelo projeto [csgo-sharecode](https://github.com/akiver/csgo-sharecode) (MIT).

## Licença

[MIT](LICENSE)
