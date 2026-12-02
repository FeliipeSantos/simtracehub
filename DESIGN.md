---
name: SimTraceHub
description: Telemetria de sim racing, sessão após sessão, em vários jogos.
colors:
  verde-box: "#2dd4bf"
  roxo-recorde: "#c46bff"
  ambar-volta: "#f5a524"
  azul-comparacao: "#38bdf8"
  ouro-terceira: "#e5c84d"
  violeta-quarta: "#a970ff"
  vermelho-alerta: "#e5484d"
  verde-limpa: "#4cc38a"
  asfalto: "#141415"
  asfalto-fundo: "#0f0f10"
  asfalto-elevado: "#181819"
  painel: "#19191b"
  painel-alto: "#232325"
  giz: "#ededed"
  giz-forte: "#ffffff"
  cinza-leitura: "#a1a1a6"
  cinza-apagado: "#85858b"
  fio: "rgba(237, 237, 237, 0.08)"
  fio-forte: "rgba(237, 237, 237, 0.16)"
typography:
  title:
    fontFamily: "system-ui, -apple-system, Segoe UI, Roboto, Helvetica Neue, Arial, sans-serif"
    fontSize: "clamp(1.75rem, 1.4rem + 1.4vw, 2.125rem)"
    fontWeight: 700
    lineHeight: 1.3
    letterSpacing: "-0.6px"
  headline:
    fontFamily: "system-ui, -apple-system, Segoe UI, Roboto, Helvetica Neue, Arial, sans-serif"
    fontSize: "1.25rem"
    fontWeight: 700
    lineHeight: 1.25
    letterSpacing: "-0.3px"
  body:
    fontFamily: "system-ui, -apple-system, Segoe UI, Roboto, Helvetica Neue, Arial, sans-serif"
    fontSize: "1rem"
    fontWeight: 400
    lineHeight: 1.6
  table-cell:
    fontFamily: "system-ui, -apple-system, Segoe UI, Roboto, Helvetica Neue, Arial, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 400
  label:
    fontFamily: "system-ui, -apple-system, Segoe UI, Roboto, Helvetica Neue, Arial, sans-serif"
    fontSize: "0.75rem"
    fontWeight: 500
  tag:
    fontFamily: "ui-monospace, SF Mono, SFMono-Regular, Menlo, Consolas, monospace"
    fontSize: "11px"
    fontWeight: 400
    lineHeight: 1.6
    letterSpacing: "2px"
  stat:
    fontFamily: "ui-monospace, SF Mono, SFMono-Regular, Menlo, Consolas, monospace"
    fontSize: "1.5rem"
    fontWeight: 700
    lineHeight: 1.2
    fontFeature: "tnum"
rounded:
  pill: "6px"
  mark: "8px"
  control: "10px"
  inset: "12px"
  card: "16px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "16px"
  card: "20px"
  card-wide: "24px"
  section: "22px"
components:
  button-primary:
    backgroundColor: "{colors.giz}"
    textColor: "#161617"
    rounded: "{rounded.control}"
    padding: "0 18px"
    height: "44px"
  button-primary-hover:
    backgroundColor: "{colors.giz-forte}"
  button-secondary:
    backgroundColor: "rgba(237, 237, 237, 0.03)"
    textColor: "{colors.giz}"
    rounded: "{rounded.control}"
    padding: "0 18px"
    height: "44px"
  button-ghost:
    textColor: "{colors.cinza-leitura}"
    rounded: "{rounded.control}"
    padding: "0 18px"
    height: "44px"
  input:
    backgroundColor: "rgba(237, 237, 237, 0.03)"
    textColor: "{colors.giz}"
    rounded: "{rounded.control}"
    padding: "10px 14px"
    height: "44px"
  card:
    backgroundColor: "{colors.painel}"
    rounded: "{rounded.card}"
    padding: "{spacing.card-wide}"
  inset:
    backgroundColor: "{colors.asfalto}"
    rounded: "{rounded.inset}"
  tab:
    textColor: "{colors.cinza-apagado}"
    rounded: "{rounded.control}"
    padding: "0 16px"
    height: "40px"
  tab-active:
    backgroundColor: "rgba(237, 237, 237, 0.08)"
    textColor: "{colors.giz}"
  best-time:
    backgroundColor: "rgba(196, 107, 255, 0.12)"
    textColor: "{colors.roxo-recorde}"
    rounded: "{rounded.pill}"
    padding: "4px 8px"
  menu-item:
    textColor: "{colors.cinza-leitura}"
    rounded: "{rounded.control}"
    padding: "0 12px"
    height: "42px"
---

# Design System: SimTraceHub

## Overview

**Creative North Star: "O Box de Engenharia"**

O SimTraceHub é a sala de telemetria do box: um ambiente escuro e silencioso onde o engenheiro lê os dados do carro sem distração. O cinza neutro ocupa quase tudo. A cor só aparece onde há informação: o recorde em roxo, a volta analisada em âmbar, as comparações nas cores das séries e o destaque escolhido pelo piloto nas marcas de navegação. Nada brilha à toa; quando algo tem cor, ela significa alguma coisa.

O clima é sóbrio e técnico. A densidade é de ferramenta de trabalho: tabelas compactas, números monoespaçados alinhados, cartões que agrupam um assunto cada. Os componentes são precisos e discretos: bordas finas, cantos suaves e a ação principal em branco, para que nada dispute atenção com os tempos e os gráficos. As páginas da área logada ocupam toda a largura da tela.

O fundo carrega uma grade técnica fina e um brilho suave na cor de destaque no topo, como a luz da tela no box escuro. É o único elemento atmosférico; o resto é dado.

**Key Characteristics:**
- Tema escuro único, em cinzas quase neutros.
- Branco como cor de ação; a cor de destaque marca o lugar, não a ação.
- Cores com significado fixo: roxo = melhor tempo, âmbar = volta principal, vermelho = volta não limpa.
- Tempos e números sempre em fonte monoespaçada com algarismos tabulares.
- Fontes do sistema (Segoe UI no Windows), sem fonte web.
- Cor de destaque escolhida pelo piloto entre 8 opções.

## Colors

Uma base de asfalto e giz quase sem saturação, com poucas cores fortes, cada uma presa a um significado.

### Primary
- **Verde Box** (#2dd4bf): a cor de destaque padrão. Aparece no logotipo, no ícone do item ativo do menu, nas etiquetas acima dos títulos, nos valores destacados e no brilho do fundo. O piloto pode trocá-la por azul (#38a8f8), índigo (#818cf8), roxo (#b47cff), rosa (#f472b6), vermelho (#ff5a5f), laranja (#fb8c3c) ou amarelo (#f2c94c); todo uso passa por `var(--brand)`, com transparências por `color-mix`.

### Secondary
- **Roxo Recorde** (#c46bff): melhor volta, recorde pessoal e melhor setor, como nas telas de cronometragem. Sempre com o fundo roxo translúcido (12%).
- **Âmbar Volta** (#f5a524): a volta principal nos gráficos (série 1) e os avisos.

### Tertiary
- **Azul Comparação** (#38bdf8), **Ouro Terceira** (#e5c84d) e **Violeta Quarta** (#a970ff): as voltas 2, 3 e 4 quando se sobrepõem voltas.
- **Verde Limpa** (#4cc38a): sucesso, volta limpa, agente online.
- **Vermelho Alerta** (#e5484d): erro, ação destrutiva e a barra da volta não limpa.

### Neutral
- **Asfalto** (#141415): fundo das páginas e dos insertos dentro dos cartões.
- **Asfalto Fundo** (#0f0f10): as áreas mais recuadas.
- **Asfalto Elevado** (#181819): faixas e cabeçalhos levemente acima do fundo.
- **Painel** (#19191b): fundo dos cartões e dos grupos de abas.
- **Painel Alto** (#232325): hover de controles, esqueletos de carregamento, fundo de select.
- **Giz** (#ededed): texto principal e o botão principal. **Giz Forte** (#ffffff): hover do botão principal.
- **Cinza Leitura** (#a1a1a6): texto secundário, descrições, itens do menu; também a cor do logotipo.
- **Cinza Apagado** (#85858b): cabeçalhos de tabela, rótulos, legendas.
- **Fio** (8% de giz) e **Fio Forte** (16% de giz): bordas de cartões, divisões de tabela, contornos de controles.

### Named Rules
**A Regra do Significado.** Cor forte só com significado: roxo é sempre melhor tempo, âmbar é sempre a volta principal, vermelho é sempre problema. Nunca usar essas cores como decoração.

**A Regra do Destaque do Piloto.** A cor de destaque vem sempre de `var(--brand)`, nunca de um verde escrito no código, porque o piloto pode trocá-la. Quando o destaque é vermelho, a barra da volta não limpa passa a cinza, para não se confundir com o destaque.

## Typography

**Display Font:** fonte do sistema (Segoe UI no Windows, SF no macOS), com Roboto, Helvetica Neue e Arial como alternativas
**Body Font:** a mesma fonte do sistema
**Label/Mono Font:** monoespaçada do sistema (Consolas no Windows, SF Mono no macOS)

**Character:** a fonte do sistema deixa a interface com cara de ferramenta nativa do PC do jogo; a monoespaçada dá aos tempos o alinhamento de uma tela de cronometragem.

### Hierarchy
- **Title** (700, de 28 a 34 px conforme a largura, 1.3, -0.6 px): o título de cada página.
- **Headline** (700, 20 px, 1.25, -0.3 px): o título de cada cartão.
- **Body** (400, 16 px, 1.6): textos corridos; descrições de página em 15 px no Cinza Leitura.
- **Table cell** (400, 14 px): células de tabela e itens de menu; 13,6 px na tabela compacta da análise de volta.
- **Label** (500, 12 px): cabeçalhos de tabela e rótulos de estatística, no Cinza Apagado.
- **Tag** (monoespaçada, 11 px, 2 px de espaçamento, maiúsculas): a etiqueta acima do título da página ("BANCO DE TELEMETRIA"), na cor de destaque.
- **Stat** (monoespaçada, 700, 24 px, algarismos tabulares): os números das estatísticas. Tempos de volta grandes, como a melhor volta da sessão, seguem o mesmo tratamento em tamanho maior.

### Named Rules
**A Regra do Cronômetro.** Todo tempo, diferença, velocidade ou contagem que se compara com outro vai em monoespaçada com algarismos tabulares, para as colunas alinharem casa por casa.

## Layout

A área logada tem um menu lateral fixo à esquerda (que pode ser recolhido para uma coluna de ícones de 60 px com o rótulo embaixo) e o conteúdo ocupando toda a largura restante, sem coluna central estreita. As páginas públicas (início, entrar, cadastrar) usam uma coluna central de até 1152 px.

Cada página abre com o bloco de título (etiqueta, título e descrição à esquerda, ações à direita), seguido de abas ou filtros e então de cartões empilhados ou em grade. O ritmo é de 16 px entre cartões, 20 a 24 px de respiro dentro do cartão e 24 px abaixo do bloco de título. Grades de estatísticas usam de 2 a 4 colunas e caem para uma no celular. Tabelas largas rolam na horizontal dentro do próprio cartão, nunca a página.

Os pontos de quebra são os padrões do Tailwind: 640, 768, 1024, 1280 e 1536 px.

## Elevation & Depth

A profundidade vem de camadas de tom (Asfalto ao fundo, Painel nos cartões, Asfalto de novo nos insertos dentro do cartão, sempre separados por um Fio de 1 px) e de uma elevação baixa nos cartões: um filete de luz no topo e uma sombra curta embaixo, que tira o cartão um pouco da página sem brilho e sem competir com os dados. Os insertos ficam planos. Sombras fortes aparecem apenas em sobreposições, como diálogos, a caixa de entrar e a janela de prévia da página inicial.

### Shadow Vocabulary
- **Elevação do cartão** (`box-shadow: inset 0 1px 0 rgba(255, 255, 255, 0.04), 0 1px 2px rgba(0, 0, 0, 0.4), 0 6px 16px -6px rgba(0, 0, 0, 0.55)`): em todo cartão.
- **Filete do botão principal** (`box-shadow: inset 0 1px 0 rgba(255, 255, 255, 0.4)`): dá relevo ao botão branco.
- **Sobreposição** (`box-shadow: 0 25px 50px -12px rgba(0, 0, 0, 0.5)`): painéis que flutuam sobre a página.

### Named Rules
**A Regra da Bancada.** Cartões descansam sobre a bancada: elevação baixa e constante, sem sombra que mude com o hover. Só o que flutua sobre a página (menus, diálogos) ganha sombra forte.

## Shapes

Cantos suaves e progressivos: quanto maior a peça, mais redondo o canto. Cartões 16 px; insertos e grupos de abas 12 px; botões, campos, abas e itens de menu 10 px; o botão quadrado de abrir linha 8 px; pílulas e o selo de melhor tempo 6 px. Bordas sempre de 1 px no Fio ou Fio Forte; nenhuma borda grossa. Estados vazios usam borda tracejada.

## Components

### Buttons
Precisos e discretos: altura fixa, peso semibold, nada de gradiente.
- **Shape:** cantos suaves (10 px), altura mínima de 44 px, 18 px de respiro lateral, texto de 14 px semibold.
- **Primary:** fundo Giz com texto quase preto (#161617) e o filete de luz no topo; é a única ação em branco da tela.
- **Hover / Focus:** o principal clareia para branco puro; o foco mostra um contorno de 2 px em giz a 60%, afastado 2 px.
- **Secondary:** fundo de giz a 3% com borda Fio Forte; clareia para 7% no hover.
- **Outline:** só a borda Fio Forte; ganha o Painel Alto no hover.
- **Ghost:** sem fundo, texto Cinza Leitura; ganha Painel Alto e texto Giz no hover.
- **Danger:** como o secundário, com texto Vermelho Alerta e borda avermelhada no hover.

### Chips
- **Pill:** 12 px semibold, 3 × 8 px de respiro, cantos de 6 px, com a cor de fundo e texto conforme o significado.
- **Badge:** borda e texto no tom (neutro, destaque, sucesso, aviso, perigo), com fundo do mesmo tom a 10%.
- **Melhor tempo:** fundo roxo a 12%, texto Roxo Recorde em negrito, sempre em monoespaçada.

### Cards / Containers
- **Corner Style:** 16 px.
- **Background:** Painel.
- **Shadow Strategy:** o filete do cartão (ver Elevation & Depth).
- **Border:** 1 px no Fio.
- **Internal Padding:** 20 px no celular e 24 px a partir de 640 px.
- **Inset (dentro do cartão):** fundo Asfalto, cantos de 12 px, borda Fio; usado para estatísticas e blocos de número.

### Inputs / Fields
- **Style:** altura mínima de 44 px, fundo de giz a 3% (o select usa Painel Alto opaco, porque a lista do navegador herda essa cor), borda Fio Forte, cantos de 10 px, texto de 16 px. O rótulo fica em cima, em 14 px no Cinza Leitura.
- **Focus:** a borda passa a Giz.
- **Error / Disabled:** borda e mensagem em Vermelho Alerta, mensagem de 12 px abaixo; desabilitado com 50% de opacidade.

### Navigation
- **Menu lateral:** itens de 42 px de altura, 14 px, Cinza Leitura; no hover, fundo de giz a 3% e texto Giz. O item da página atual tem borda de giz a 12%, fundo de giz a 6%, texto Giz semibold e o ícone na cor de destaque.
- **Menu recolhido:** itens de 60 × 56 px com o rótulo de 10 px embaixo do ícone.
- **Abas (fx-seg):** um grupo com fundo Painel, borda Fio e 4 px de respiro; cada aba tem 40 px de altura, 14 px semibold, Cinza Apagado. A aba ativa ganha fundo de giz a 8%, borda Fio Forte e texto Giz. A variante de destaque usa a cor de destaque a 14% de fundo e 40% de borda.
- **Trilha:** link de volta "← Pistas" em 13 px Cinza Leitura, seguido de "/" e do lugar atual em Giz.

### Data Table
A peça central do sistema: sessões, voltas, classificações.
- Cabeçalho de 12 px peso 500 no Cinza Apagado; células de 14 px com 16 px de respiro lateral e divisão superior no Fio.
- Hover da linha: fundo de giz a 2,5%.
- Linhas que abrem algo terminam com o botão quadrado "›" (32 px, borda Fio Forte, cantos de 8 px), e a linha inteira é clicável.
- Variante compacta (análise de volta): cabeçalho com fundo de branco a 3% e células de 13,6 px.

### Page Header
Etiqueta monoespaçada na cor de destaque, título de página e descrição em Cinza Leitura, com as ações alinhadas à direita na mesma linha.

## Do's and Don'ts

### Do:
- **Do** usar `var(--brand)` (e `color-mix` para transparências) em toda marca de destaque, para respeitar a cor que o piloto escolheu.
- **Do** mostrar tempos, diferenças e velocidades em monoespaçada com algarismos tabulares.
- **Do** reservar o roxo (#c46bff) para melhor tempo e recorde, o âmbar (#f5a524) para a volta principal e o vermelho (#e5484d) para problema.
- **Do** agrupar cada assunto num cartão (Painel, 16 px, borda Fio) e os números dentro dele em insertos (Asfalto, 12 px).
- **Do** deixar a página ocupar toda a largura na área logada e a tabela rolar dentro do cartão.
- **Do** manter o botão principal em Giz com texto escuro, um por área.

### Don't:
- **Don't** escrever um verde (ou qualquer cor de destaque) direto no código; o piloto pode ter escolhido outra.
- **Don't** usar o roxo, o âmbar ou o vermelho como decoração ou para chamar atenção sem significado.
- **Don't** usar fontes web ou trocar a fonte do sistema.
- **Don't** criar uma tela clara: o sistema é só escuro (`color-scheme: dark`).
- **Don't** usar bordas grossas, gradientes em botões ou sombras que mudam com o hover em cartões.
