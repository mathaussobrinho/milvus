# Backend dos contratos de chamados (29/12/2026)

Implementa `apps/web/docs/frontend-contratos-api.md` (PR #7) + resposta por e-mail.
PR empilhado no #5 (`fix/auditoria-backend-2026-12-29`), sem merge.

## O que entrou

1. **Funcionários no portal** — `GET /api/v1/public/employees?code=` lista os
   funcionários do cliente (nome/setor/cargo, e-mail mascarado) para a pessoa
   se identificar a cada chamado em PC compartilhado. `POST /public/tickets`
   aceita `requesterEmployeeId`: dados vêm do cadastro e o chamado guarda o
   vínculo (`requester_employee_id`). Pessoa nova continua cadastrada na hora
   por nome+e-mail e já fica vinculada.
2. **Protocolo humano** — `protocol` (`"#1042"`, sequencial por tenant) na
   criação (painel e portal, inclusive replay de idempotência), lista e
   detalhe do painel, `my-tickets` e detalhe do portal, relatórios CSV/PDF e
   assuntos dos e-mails. Busca do painel aceita `#1042`/`1042`. Contador no
   tenant, incrementado em transação; migration faz backfill na ordem de
   abertura e inicializa o contador.
3. **Reabertura** — `POST /tickets/{id}/reopen` (painel) e
   `POST /public/tickets/{id}/reopen` (portal, mesma autorização de leitura:
   token do solicitante ou agente dono). Janela de 7 dias após a resolução,
   status volta para `in_progress` (com responsável) ou `open`, `resolvedAt`
   limpo, SLA de resolução recalculado da reabertura, evento `reopened`.
4. **Ranking** — `GET /reports/analyst-ranking?period=7d|30d|90d` com
   `resolvedCount`, `avgResolutionMinutes` (tempo de relógio abertura→
   resolução), `slaCompliancePercent` (% dentro do prazo de resolução) e
   `firstResponseCount`, ordenado por resolvidos. Inclui analistas com zero.
5. **Painel com solicitante/responsável** — `POST /tickets` aceita
   `requesterName/Email/Phone/Department/Role`, `requesterEmployeeId` e
   `assigneeAnalystId`, persistidos na criação (avisos por e-mail saem para o
   solicitante). Inválido = 400, nunca silêncio.
6. **Responder pelo e-mail** — avisos ao solicitante saem com
   `Reply-To: respostas+<token>@<Email:ReplyDomain>` e o texto da resposta da
   equipe no corpo. Token derivado por HMAC de chamado+e-mail (estável entre
   avisos; só o hash no banco, expira em 90 dias). O receptor da caixa entrega
   em `POST /api/v1/inbound/email` JSON
   `{messageId, from, to, subject, textBody, autoSubmitted, precedence}`
   assinado com HMAC-SHA256 do corpo cru usando `Email:InboundSecret`
   (header `X-VisoHelp-Signature: sha256=<hex>`). Valida token + From ==
   solicitante, rejeita auto-reply/bulk/MAILER-DAEMON (anti-loop), remove
   histórico citado, dedupe por Message-ID (`email_inbound`), chamado
   encerrado não aceita. Vira comentário do cliente + auditoria
   `client_comment` (actorType `email`) + aviso à equipe.

## Configuração (deploy)

Migration `BackendContratosChamados` antes de subir a API nova
(`bash deploy/vps-update.sh` já faz migrate → build → up). Colunas/tabelas
novas são aditivas; API antiga ignora.

Responder por e-mail só liga com as duas variáveis no `.env` da VPS:

```
EMAIL_REPLY_DOMAIN=respostas.<dominio>
EMAIL_INBOUND_SECRET=<segredo longo, só na VPS/cofre>
```

E um receptor entregando a caixa `respostas@<dominio>` (plus-addressing ou
catch-all preservando o `+token`) no webhook assinado — caixa IMAP do
provedor atual ou MX do subdomínio na VPS. Sem isso, nenhum Reply-To de
token é emitido e o restante funciona igual.

## Verificação

Build limpo (0 warnings). Smoke test local (SQLite temporário) exercitando
signup → cliente/funcionário → lista do portal → abertura com funcionário
(#1) → abertura no painel com solicitante/responsável (#2) → comentário →
resolver → ranking → reabrir → resposta por e-mail assinada virando
comentário: OK. Testes xUnit novos em `BackendContratosTests` (4 fatos);
nesta VM o vstest não conecta ao testhost (limitação conhecida do ambiente),
então a suíte completa roda no CI.
