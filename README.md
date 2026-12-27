# MediaBar

Controle para Spotify e **volume por aplicativo** direto na barra de tarefas do Windows 11.

![MediaBar na barra de tarefas](docs/mediabar.png)

- Capa, música e artista, anterior, tocar/pausar, próxima e volume
- Roda do mouse em cima do controle muda o volume do Spotify, sem mexer no resto do PC
- Mixer num clique: volume e mudo de cada app com som aberto, como jogos, navegador e Discord
- Limite para apps novos: um jogo que começa a 100% é baixado para o volume que você escolher
- Esquerda ou direita da barra, em qualquer monitor
- Tema, cor, fundo, tamanhos e partes visíveis personalizáveis
- Some em tela cheia; com o Spotify fechado, fica só o botão do mixer
- Não pede login nem Premium, não acessa a internet e não coleta dados

## Baixar

1. Baixe o `MediaBar.zip` em **Releases** e extraia numa pasta fixa.
2. Abra o `MediaBar.exe`. Sem assinatura digital, o Windows pode avisar: **Mais informações → Executar assim mesmo**.
3. Abra o Spotify e toque uma música.

Funciona no Windows 11 de 64 bits. O Windows 10 (1903+) está em teste.

## Personalizar

Clique com o botão direito no controle ou abra o `MediaBar.exe` de novo.

![Tela de personalização](docs/personalizar.png)

## Mixer e limite para apps novos

![Volume por aplicativo](docs/mixer.png)

Clique no botão à direita da porcentagem para abrir o mixer. Para se proteger de jogos que começam altos demais, ligue *Personalizar → Baixar o volume de apps novos*. O ajuste acontece só na primeira vez que o app toca som; depois, vale o que você escolher. Um instante de som alto ainda pode escapar.

O MediaBar usa apenas o mixer do Windows. Ele não abre nem modifica o processo dos jogos.

## Perguntas comuns

**A capa não aparece.** No Spotify, ligue *Configurações → Exibir → Sobreposição de mídia*, saia dele por completo e abra de novo.

**O volume dentro do Spotify não se move.** O MediaBar usa o volume do Spotify no mixer do Windows, que é separado. Ele não controla músicas tocando no celular ou em outro aparelho.

**Encontrei um problema.** Botão direito → *Salvar diagnóstico* e anexe o `diagnostico.txt` numa issue.

## Compilar

Não precisa instalar nada; usa o compilador C# que vem no Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

## English

A tiny Spotify controller that sits on the Windows 11 taskbar, with album art, a per-app volume mixer and an optional volume cap for newly launched apps (so new games don't blast at 100%). No login, no Premium, no network access. The interface is in Portuguese for now.

## Créditos

Criado por **kloudmb**. Licença [MIT](LICENSE).

MediaBar não é afiliado, patrocinado nem aprovado pelo Spotify. Spotify é marca registrada da Spotify AB.
