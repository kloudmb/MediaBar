# MediaBar: design

**Para quê:** controlar o Spotify, inclusive o volume só dele, sem abrir o app. O mod Taskbar Music Lounge, do Windhawk, só muda o volume do PC inteiro; outros mods (taskbar-media-widget, taskbar-fluent-media-player) têm volume por app.

**Abordagens**
- Barrinha sempre visível (**escolhida**): tudo a um gesto; ocupa mais espaço.
- Ícone com painel: discreto, mas com um clique a mais.
- Técnica: app C#/WPF próprio sobre a barra, em vez de mod injetado no Explorer. Usa o compilador do Windows, sem instalar nada.

**Comportamento**
- Capa, música/artista, anterior, tocar/pausar, próxima, mudo, volume e porcentagem.
- Roda do mouse muda o volume; clicar na capa ou no texto abre o Spotify; botão direito abre o menu.
- Só o Spotify é controlado. O volume é o do mixer do Windows (não move o controle interno do Spotify; só vale para este PC).
- Sem a integração de mídia do Spotify, usa o título da janela e WM_APPCOMMAND (sem capa).
- Some em tela cheia e com o Spotify fechado. Encolhe o texto para não cobrir os ícones.

**Personalização (ao vivo, salva em settings.ini ao lado do exe)**
lado, ajuste fino, monitor, partes visíveis, larguras, tamanho da letra, tema, cor, fundo, passo do volume, quando esconder, iniciar com o Windows.

**Fora do escopo:** playlists, busca, curtir, volume em outros aparelhos.

## Mixer e limite para apps novos (1.3)

**Para quê:** jogos novos começam a 100% e incomodam. O mixer resolve depois; o limite evita antes.

**Abordagens**
- Painel aberto pela barrinha + limite na primeira aparição (**escolhida**).
- Só o mixer: mais simples, mas o susto continua.
- Limitar sempre: brigaria com o volume que a pessoa escolheu.

**Regras**
- O app é identificado pelo texto da sessão de áudio; o processo dele não é aberto.
- Limita uma vez por app. Ajuste feito no painel encerra o limite para aquele app.
- Ao ligar a opção, os apps já presentes viram conhecidos. A lista fica em apps-conhecidos.txt.
- Spotify e sons do Windows ficam de fora do limite.

## Versão para Linux

**Abordagens**
- Miniaplicativo do Cinnamon (**escolhida**): o painel já resolve posição, monitor, tela cheia, tema e início automático. Só funciona no Cinnamon.
- Janela sobre o painel, como no Windows: serviria a mais ambientes, mas teria de adivinhar o espaço livre em cada um e não funciona bem no Wayland.

**Regras**
- Música e controles pelo MPRIS; volume pelo Cvc, a mesma biblioteca do applet de som do Cinnamon.
- Roda dentro do processo do Cinnamon: D-Bus, capa e rede são sempre assíncronos, e tudo é desligado ao remover.
- O limite para apps novos segue as mesmas regras do Windows (`linux/mediabar@kloudmb/logica.js`).
