# VisoHelp

VisoHelp e uma plataforma de Service Desk e Inventario de TI com foco em:
- gestao de tickets e SLA;
- inventario automatico de dispositivos;
- monitoramento operacional com alertas;
- experiencia multiplataforma (web, desktop, mobile e agente Windows).

## Stack inicial
- Backend: ASP.NET Core (`apps/backend`)
- Agente Windows: .NET Worker (`apps/agent`)
- Web: Next.js + TypeScript (`apps/web`)
- Desktop: React + Vite (`apps/desktop`)
- Mobile: React Native + Expo (`apps/mobile`)
- Banco alvo de producao: PostgreSQL

## Estrategia de ambiente
- Desenvolvimento local-first (tudo local para teste rapido)
- Producao na VPS com PostgreSQL

## Como executar localmente

Abra **dois terminais**. Em ambos, entre primeiro na pasta do repositorio (exemplo no Windows):

```powershell
cd "C:\Users\Mathaus Sobrinho\Documents\Mathaus\Projetos\Projeto Milvus"
```

Nao use `...` no caminho — isso era so exemplo na documentacao.

**Terminal 1 — API (porta 5212):**

```powershell
dotnet run --project apps\backend\VisoHelp.Api.csproj --launch-profile http
```

**Terminal 2 — Web (porta 3000):**

```powershell
cd apps\web
npm run dev
```

Se aparecer `address already in use` na porta **5212**, a API **ja esta rodando** em outro terminal ou processo. Opcoes:

- Manter a instancia que ja esta ativa e **nao** subir outra; teste `http://127.0.0.1:5212/api/health`
- Ou encerrar e subir de novo:

```powershell
taskkill /IM VisoHelp.Api.exe /F
```

Para ver o que usa a porta 5212:

```powershell
netstat -ano | findstr :5212
```

URLs tipicas com os servicos ligados:

- **Web (painel):** [http://127.0.0.1:3000/dashboard](http://127.0.0.1:3000/dashboard) (raiz `/` redireciona para `/dashboard`)
- **Tickets:** [http://127.0.0.1:3000/tickets](http://127.0.0.1:3000/tickets)
- **Inventario:** [http://127.0.0.1:3000/inventario](http://127.0.0.1:3000/inventario)
- **API + Swagger:** [http://127.0.0.1:5212/swagger](http://127.0.0.1:5212/swagger)
- **Health:** [http://127.0.0.1:5212/api/health](http://127.0.0.1:5212/api/health)
- **Desktop (Vite):** [http://127.0.0.1:5173](http://127.0.0.1:5173) — le dados reais de `/api/v1/dashboard/overview`

A variavel `NEXT_PUBLIC_API_URL` em `apps/web/.env.local` e `VITE_API_URL` em `apps/desktop/.env.development` apontam para a API (padrao `http://127.0.0.1:5212`).

### API REST (v1)

- `GET /api/v1/dashboard/overview`
- `GET /api/v1/tickets` · `POST /api/v1/tickets` · `PATCH /api/v1/tickets/{id}`
- `GET /api/v1/devices`
- `POST /api/v1/agent/sync` — agente Windows envia inventario (campo `agentKey` unico por maquina)

Em **Development**, a API aplica migracoes automaticamente ao subir (`MigrateAsync`).

**Seguranca (Fase 0):** nenhum segredo fica versionado. `appsettings.json` e
`appsettings.Development.json` nao contem connection string, chave JWT nem senha
do master. Em desenvolvimento, configure com user-secrets:

```bash
cd apps/backend
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=visohelp_dev;Username=postgres;Password=<sua-senha-local>"
dotnet user-secrets set "Jwt:Key" "<chave-aleatoria-com-32-ou-mais-caracteres>"
dotnet user-secrets set "MasterAnalyst:Password" "<senha-do-master-local>"
```

Em producao, use variaveis de ambiente (ver `.env.example` na raiz e
`docker-compose.yml`): `ConnectionStrings__Postgres`, `Jwt__Key`,
`MasterAnalyst__Email`, `MasterAnalyst__Password`. A API nao sobe sem
connection string e `Jwt:Key` (>= 32 caracteres).

> ⚠️ Valores antigos ja estiveram neste repositorio publico (chave JWT,
> connection string e senha do master em `appsettings*.json`). Remover dos
> arquivos nao apaga o historico do Git: **rotacione esses tres segredos** e
> avalie limpar o historico / tornar o repositorio privado.

### Backend
```bash
cd apps/backend
dotnet run
```

### Agente
```bash
cd apps/agent
dotnet run
```

### Web
```bash
cd apps/web
npm run dev
```

### Desktop
```bash
cd apps/desktop
npm run dev
```

### Mobile
```bash
cd apps/mobile
npm start
```

## Paleta VisoHelp
- Branco: base e superficies
- Vermelho: alertas e criticidade
- Azul: acoes primarias
- Preto: estrutura e tema escuro

## Backend multi-tenant (Fases 1-2)

- **Tenant**: cada empresa e um tenant (slug). Cadastro self-service em
  `POST /api/v1/auth/signup` cria tenant trial de 7 dias + admin e ja devolve
  o JWT. Login resolve o tenant pelo usuario (se o e-mail existir em mais de
  uma empresa, informe `tenantSlug`). Dados legados = tenant `default`.
  Isolamento por query filters do EF + claim `tenant_id`.
- **Portal**: codigo publico do cliente (10 caracteres, rotacionavel por
  Admin em `POST /clients/{id}/rotate-public-code`) resolve tenant+cliente.
  Ler/responder chamado exige token do solicitante enviado por e-mail
  (`POST /public/requester-access`, vale 24h) ou o agentKey do dispositivo;
  e-mail digitado sozinho nao autoriza mais.
- **Agente**: primeiro sync exige o codigo publico do cliente; sync nunca
  move dispositivo de cliente/tenant (409). Chave do agente aparece mascarada;
  rotacao por Admin em `POST /devices/{id}/rotate-agent-key`.
- **E-mail (SMTP por env)**: `Email__Host/Port/User/Password/From/EnableSsl`.
  Sem SMTP, envio e no-op e nenhum fluxo quebra. Cobre cadastro, reset de
  senha, chamado aberto/atualizado/encerrado e alerta de SLA.
- **SLA**: prazos por prioridade em minutos de horario comercial do tenant
  (`GET/PUT /tenant/sla-policies`, `GET/PATCH /tenant`), `FirstResponseAt`/
  `ResolvedAt`, alertas em `GET /sla/alerts` + e-mail automatico no estouro,
  auditoria em `GET /tickets/{id}/events`, exportacao
  `GET /reports/tickets.csv` e `.pdf`.
- **Chave de servico (Muse)**: Admin gera em `POST /admin/service-keys`
  (valor aparece uma vez; no banco so o hash SHA-256). Uso:
  `Authorization: Bearer vh_live_...`, escopo operacional do tenant (sem
  excluir/gerir analistas/chaves), rate limit proprio. Rotacao/revogacao nos
  mesmos endpoints. Bootstrap opcional por env `ServiceApi__KeyHash` (hash) +
  `ServiceApi__TenantId`.
- **Paginacao**: listas aceitam `?page=&pageSize=` e devolvem
  `{items,page,pageSize,total}`; sem parametros, lista pura (compat).
- **Testes**: `dotnet test apps/backend.Tests/VisoHelp.Api.Tests.csproj`
  (inclui isolamento tenant A != B).
