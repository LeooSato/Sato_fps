# Sistema de design do Sato_fps

Gerado com a skill UI UX Pro Max (`.claude/skills/ui-ux-pro-max`) em 17/12/2026 e ajustado para um app de Windows em WPF.

## De onde veio cada escolha

- **Estilo:** `"desktop system utility settings dark" --design-system`, que retornou *Minimalism & Swiss Style* ("Enterprise apps, dashboards, professional tools"; custo de desempenho baixo, risco de acessibilidade baixo).
  - A primeira busca (`"gaming PC performance optimizer utility dark"`) retornou *3D & Hyperrealism*, com página de venda e WebGL. Não serve para um app utilitário, então foi descartada, como a regra da skill manda ("retry once with a narrower rewrite").
- **Cores:** `"gaming dark purple" --domain color`, perfil *Gaming* ("Neon purple + rose action").
- **Fonte:** a skill sugere Inter (utilitário) ou Russo One com Chakra Petch (gamer). Ficou a **Segoe UI Variable**, que vem com o Windows e é do mesmo estilo da Inter. Trocar exigiria baixar e embutir a fonte no app (fica para quando você quiser).
- **WPF:** `--stack wpf`:
  - cores e estilos em ResourceDictionary, nada de cor solta nos elementos;
  - `StaticResource`;
  - estilos implícitos e variantes com `BasedOn`;
  - `ControlTemplate` próprio;
  - navegação por teclado;
  - `PerMonitorV2` no manifesto;
  - tamanhos com `*` e `Auto`;
  - ícones vetoriais (fonte de ícones do Windows).

## Cores (tokens)

| Token | Valor | Uso |
|---|---|---|
| Fundo | `#0F0F23` | janela |
| Lateral | `#121229` | barra de navegação |
| Cartao | `#1E1C35` | cartões e painéis |
| CartaoHover | `#27253D` | cartão com o mouse em cima (4% de branco) |
| Chip | `#27273B` | selos neutros, campos |
| Borda | `#302E45` | contorno decorativo (8% de branco, como nas paletas escuras da skill) |
| BordaForte | `#4C1D95` | item ativo da navegação, cartão selecionado |
| Texto | `#E2E8F0` | texto principal |
| TextoSec | `#94A3B8` | descrições |
| Primaria | `#7C3AED` | botão principal, destaque |
| PrimariaHover | `#6D28D9` | botão principal com o mouse em cima |
| Secundaria | `#A78BFA` | anel de foco, ícones de destaque |
| Rosa | `#F43F5E` | "Pode piorar", ações perigosas |
| Perigo | `#EF4444` | erro |
| Verde | `#22C55E` | Ativo, Comprovado |
| Ambar | `#F59E0B` | Reinicie o PC, Sem efeito comprovado |

Selos (texto sobre fundo tingido):

| Tipo | Texto | Fundo |
|---|---|---|
| Verde | `#4ADE80` | `#1F373C` |
| Âmbar | `#FBBF24` | `#40312E` |
| Rosa | `#FB7185` | `#40223C` |
| Violeta | `#C4B5FD` | `#33235D` |
| Neutro | `#94A3B8` | `#27273B` |

## Contraste medido (WCAG)

Todas as combinações de texto passam do mínimo de 4,5:1:

| Combinação | Contraste |
|---|---|
| texto sobre fundo | 15,31:1 |
| texto sobre cartão | 13,38:1 |
| texto secundário sobre fundo | 7,36:1 |
| texto secundário sobre cartão | 6,44:1 |
| texto secundário sobre chip | 5,69:1 |
| branco sobre botão principal | 5,70:1 |
| branco sobre botão principal com o mouse em cima | 7,10:1 |
| selo verde | 7,22:1 |
| selo âmbar | 7,41:1 |
| selo rosa | 5,16:1 |
| selo violeta | 7,39:1 |

O anel de foco tem 6,06:1 sobre o cartão (o mínimo para não-texto é 3:1). A borda decorativa tem 1,26:1 de propósito: o cartão se separa do fundo pela cor de fundo, e não pela borda.

## Tipografia (Segoe UI Variable, com Segoe UI como reserva)

| Papel | Tamanho | Peso |
|---|---|---|
| Título da página | 24 | SemiBold |
| Título de seção | 16 | SemiBold |
| Título do cartão | 15 | SemiBold |
| Corpo | 14 | Regular, altura de linha 20 |
| Descrição | 13 | Regular, cor TextoSec, altura de linha 19 |
| Selo e legenda | 12 | Medium, o mínimo do app |

## Espaço, cantos e movimento

- **Espaçamento:** 4, 8, 12, 16, 24 e 32. Cartão com 20 de recheio e 16 entre cartões.
- **Cantos:** 6 nos selos, 10 nos botões, 14 nos cartões e 16 nos diálogos.
- **Sombras:** nenhuma nos cartões, como manda o estilo Swiss (e em WPF sombra pesa no desenho). Só os diálogos têm uma sombra suave.
- **Movimento:**
  - troca de cor no hover em 150 ms, com desaceleração;
  - entrada de página com fade de 120 ms;
  - nada pula de lugar;
  - se o Windows estiver sem animações (o perfil "Desempenho" do próprio app desliga), o app também não anima.

## Estados

- **Hover:** cartão e botões clareiam 4%.
- **Pressionado:** escurece.
- **Foco por teclado:** anel de 2 px `#A78BFA`, sempre visível.
- **Desabilitado:** 45% de opacidade e o motivo na dica.
- **Ação demorada:** o botão fica desabilitado, mostrando "Aplicando…".
- **Resultado:** aviso no rodapé, que some em 4 s.
- **Confirmação:** ações que não voltam (limpeza, desfazer tudo) pedem confirmação, com o botão perigoso em rosa e separado.

## Ícones

Segoe Fluent Icons (Windows 11), com Segoe MDL2 Assets como reserva (Windows 10). É um conjunto só, sempre em contorno. Nada de emoji.

## Evitar

- 3D, hiper-realismo, brilho neon em excesso e animações longas.
- Cor solta nos elementos (tudo vem dos tokens).
- Texto menor que 12.
- Informação só por cor: todo selo tem texto.
