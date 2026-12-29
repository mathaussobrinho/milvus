# Agente Windows + inventário automático

## O que o agente coleta (sync a cada 2 min)
Hostname, usuário logado, SO (nome + build, via WMI), IP/MAC da interface
real (com gateway; ignora link-local 169.254 e desprioriza virtual/VPN),
RAM total, disco do sistema (total, livre, tipo HD/SSD/NVMe + modelo),
CPU, GPU, temperatura ACPI (zona mais quente; muitos desktops não expõem
sensor → null), antivírus com status (ativo/desativado/desatualizado),
último boot e versão do agente. Painel (Inventário) exibe tudo e avisa
"agente antigo" quando a versão não é reportada.

## Instalação / KEY
Assistente aceita o código público atual (10 caracteres; colar com
espaços/hífens ok). Config e chave do agente ficam em
`%ProgramData%\VisoHelp` (por máquina): PC compartilhado com vários
logins continua sendo **um** dispositivo, sem refazer o assistente.

## Reinstalação sem duplicar (quarentena)
MAC nunca é credencial (sem adoção automática — PR #5). Se um agente com
chave nova sincroniza com MAC/hostname de dispositivo ativo do mesmo
cliente, ele nasce **pendente** (quarentena): sincroniza inventário, mas
não abre chamado, não lista chamados e não entra nas contagens. No
painel (Inventário → dispositivo → "Aguardando aprovação") um Admin:
- **Fundir no dispositivo existente** — chave nova passa a valer no
  cadastro antigo; histórico/chamados preservados; pendente some.
- **Aprovar como novo** — era outra máquina mesmo.
- **Rejeitar** — remove o pendente.

## Abrir chamado identificado pelo dispositivo
Atalho da área de trabalho e menu da bandeja chamam o agente, que pede
link de uso único (5 min) à API (`POST /api/v1/agent/portal-link`,
header `X-Agent-Key`) e abre o portal com `#deviceToken=` no fragmento
(não vai p/ log). O portal troca por sessão do dispositivo (2 h, só na
aba, `sessionStorage`). A chave longa do agente nunca vai p/ URL nem p/
o navegador. Nome/e-mail da pessoa **não são salvos no PC** (nem
localStorage nem sessionStorage): cada solicitante se identifica ao
abrir o chamado; fechar a aba encerra.

## Pacote / deploy
`installer/publish-release.ps1` (Windows) gera exe + ZIP com
`agent-version.txt`. Copiar o ZIP p/ `apps/web/public/downloads/` antes
do build da web. `deploy/vps-update.sh` avisa se o ZIP estiver ausente
ou mais velho que o código do agente. Suba `<Version>` no
`VisoHelp.Agent.csproj` a cada release (inventário mostra a versão).
