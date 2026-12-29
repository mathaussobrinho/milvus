# Contratos de API assumidos pelo frontend (29/12/2026)

O front já consome os endpoints abaixo de forma tolerante: enquanto o
backend não os expõe, a tela cai num estado honesto (formulário de pessoa
nova, referência curta do GUID, ranking vazio, erro visível ao reabrir) —
nenhum dado inventado é apresentado como real. Implementar no backend
liga cada recurso sem nova alteração de front.

## 1. Funcionários da empresa no portal (PC compartilhado)

`GET /api/v1/public/employees?code={codigoPublico}` (rate limit `public`)

```json
[{ "id": "guid", "name": "Maria Rocha", "department": "Recepção", "role": "Recepcionista", "email": "maria@empresa.com.br" }]
```

- Só funcionários ativos do cliente do código; ordenar por nome.
- `email` pode vir mascarado/omitido: o front pede a confirmação do
  e-mail na tela antes de enviar.
- Privacidade: o código público passa a listar nomes da empresa para
  quem tem o link. Se isso for inaceitável para algum cliente, prever
  flag no cliente para desligar a lista (front já trata ausência).

`POST /api/v1/public/tickets` ganha `requesterEmployeeId` (guid|null):
quando presente, o backend resolve nome/e-mail/setor/cargo do cadastro
(ignorando divergência do payload) e vincula o chamado ao funcionário.
Pessoa nova (sem `requesterEmployeeId`) continua sendo cadastrada na
hora a partir de nome+e-mail, como hoje (`EnsureClientEmployeeFromPortal`).

## 2. Protocolo humano do chamado

Adicionar `protocol` (string ou número, ex.: `1042` ou `"#1042"`,
sequencial por tenant) em:

- resposta de `POST /api/v1/public/tickets` e `POST /api/v1/tickets`
  (`{ id, protocol }`),
- `GET /api/v1/public/my-tickets`, `GET /api/v1/public/tickets/{id}`,
- `GET /api/v1/tickets` (lista) e `GET /api/v1/tickets/{id}` (detalhe).

O front também aceita `ticketNumber`/`number`/`humanId`/`displayId`
(`src/lib/ticket-protocol.ts`), mas o nome canônico pedido é `protocol`.

## 3. Reabertura de chamado

- Painel: `POST /api/v1/tickets/{id}/reopen` (autenticado) → `204`,
  status volta para `open` (ou `in_progress` se houver responsável),
  `resolvedAt` limpo, evento `reopened` no histórico, SLA recalculado
  ou janela de reabertura (ex.: 7 dias) com erro claro fora dela.
- Portal: `POST /api/v1/public/tickets/{id}/reopen`
  `{ publicCode, agentKey, requesterToken }` — mesma autorização de
  leitura do portal; só o solicitante/dispositivo dono reabre.

Hoje chamado terminal é somente leitura no backend, então o botão
mostra o erro retornado até o endpoint existir.

## 4. Ranking de analistas

`GET /api/v1/reports/analyst-ranking?period=7d|30d|90d` (autenticado)

```json
{
  "period": "30d",
  "items": [
    {
      "analystId": "guid",
      "analystName": "Maria Rocha",
      "resolvedCount": 42,
      "avgResolutionMinutes": 380,
      "slaCompliancePercent": 94
    }
  ]
}
```

- `resolvedCount`: chamados resolvidos/fechados no período por
  responsável no encerramento.
- `avgResolutionMinutes`: média abertura→resolução (ideal: horário
  comercial, mesma base do SLA); `null` sem resolvidos.
- `slaCompliancePercent`: % dos resolvidos dentro do prazo de
  resolução; `null` sem base.
- Ordenar por `resolvedCount` desc (o front reordena por segurança).
- Enquanto retornar `404`, a tela `/ranking` mostra estado vazio
  honesto com pódio/gráfico prontos para os dados reais.

## 5. Criação pelo painel com solicitante e responsável

`POST /api/v1/tickets` passa a aceitar (hoje são ignorados em silêncio):

```json
{
  "requesterName": "Maria Rocha",
  "requesterEmail": "maria@empresa.com.br",
  "requesterPhone": null,
  "requesterDepartment": "Recepção",
  "assigneeAnalystId": "guid"
}
```

Persistir a pessoa solicitante no chamado (para os avisos por e-mail
saírem) e o responsável já na criação. Enquanto isso, o front aplica o
responsável via `PATCH /tickets/{id}` logo após criar e cadastra a
pessoa em `POST /clients/{id}/employees`.
