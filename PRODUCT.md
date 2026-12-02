# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

Piloto individual de sim racing, amador ou entusiasta, que joga no PC (ou no PS5, no caso do GT7) e quer entender a própria pilotagem para melhorar volta a volta. Ele grava as sessões sem pensar nisso (o SimTraceHub Agent roda em segundo plano perto do relógio do Windows) e abre o site depois, ou entre uma sessão e outra, para ver onde ganhou e onde perdeu tempo.

Equipes, ligas e treinadores não são público atual.

## Product Purpose

Guardar e analisar a telemetria das sessões do piloto: cada sessão e cada volta, com velocidade, pedais, marcha, RPM, volante, posição, pneus e os canais extras que o jogo fornece. Mostra melhor volta, volta ideal pela soma dos melhores setores, consistência, análise por curva, comparação de voltas e classificações por pista e carro.

Sucesso: o piloto descobre onde perde tempo e vê, sessão após sessão, que está ficando mais rápido.

## Positioning

- **Vários jogos num só lugar:** AMS2, Assetto Corsa, Assetto Corsa Competizione, F1 25/26, GT7, iRacing e RaceRoom na mesma conta e no mesmo formato de análise.
- **Evolução ao longo do tempo:** histórico de todas as sessões, recordes pessoais, evolução por pista e carro e evolução curva a curva, além da comparação com outros pilotos nas classificações.

## Operating Context

- O SimTraceHub Agent (Windows) detecta o jogo, captura a telemetria a cerca de 60 Hz e envia em lotes; sem internet, guarda e reenvia sem duplicar.
- O GT7 é lido pela rede, do PS5.
- O site é usado depois da sessão ou entre sessões, em geral no próprio PC do jogo; também pode ser aberto no celular.
- Fluxo típico: Painel → Sessões → detalhe da sessão → volta, análise por curva ou comparação; Classificações e Evolução escolhem jogo → pista → carro.

## Capabilities and Constraints

- Cada jogo entrega canais diferentes. A interface mostra só o que o jogo fornece e nunca calcula ou inventa um canal que ele não envia (ex.: iRacing não tem posição no mapa nem setores; GT7 não tem forças G nem temperatura de freio).
- As sessões são privadas: ninguém além do dono vê a telemetria dele. Classificações mostram tempos de outros pilotos.
- Interface em português (pt-BR). Unidades e fuso horário configuráveis pelo usuário.
- O usuário escolhe a cor de destaque da interface.
- Código aberto sob AGPL-3.0; quem hospeda uma versão modificada precisa oferecer o código-fonte.
- Modelo de negócio: **em aberto.** Hoje todo cadastro recebe um plano gratuito; planos pagos não foram decididos.

## Brand Commitments

- Nome: SimTraceHub (o app do Windows é o SimTraceHub Agent).
- Marca e logotipo existentes no frontend (`LogoMark`).

## Evidence on Hand

- Nenhum depoimento, número de usuários, cliente, benchmark ou prêmio. Não inventar nenhum.
- Os dados de demonstração do ambiente local são fictícios e não podem ser apresentados como dados reais.
- Funcionalidades em roadmap (ex.: comparação entre equipes) não podem ser anunciadas como prontas.

## Product Principles

1. **Só o que o jogo mede.** Nenhuma métrica fictícia apresentada como real; um dado ausente aparece como ausente.
2. **Onde está o tempo.** Toda tela responde onde o piloto ganha ou perde tempo, não só quanto.
3. **Um formato para todos os jogos.** O mesmo raciocínio e as mesmas telas servem a qualquer jogo, ressalvado o que cada um não fornece.
4. **Progresso visível.** O histórico mostra a evolução do piloto ao longo das sessões, não só a última.
5. **Os dados são do piloto.** Privacidade por padrão; o piloto controla dispositivos e sessões.
