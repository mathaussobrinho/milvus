# Identidade visual do VisoHelp

Identidade **própria do VisoHelp** (service desk), separada de qualquer outra
marca da casa. Nada de roxo/azul de outra identidade: a cor do produto é o
**teal (verde-azulado) com grafite esverdeado** — calma de operação, leitura
de "resolvido" e contraste alto nos dois temas.

## Marca

- Símbolo: um **"V" cujo braço direito sobe como um check** (chamado
  resolvido), em branco sobre quadrado arredondado com gradiente teal
  (`#14b8a6` → `#0f766e`), com um ponto claro no topo do check.
- Desenhado em SVG no código: `src/components/brand/Logo.tsx`
  (`LogoMark`/`VisoHelpLogo`), reutilizado em sidebar, login/cadastro,
  portal do cliente e barra mobile.
- Favicon: `src/app/icon.svg` (+ cópia em `public/favicon.svg`).
  Compartilhamento: `public/og.svg`.
- Assinatura: "Viso**Help**" (Help em teal) + subtítulo "Service Desk"
  (ou "Portal do cliente" no portal).

## Tokens de cor

Definidos em `src/app/globals.css` (`:root` claro, `.dark` escuro) e
expostos ao Tailwind como `bg-primary`, `text-muted`, `border-border` etc.
**Vermelho é só perigo** (excluir, SLA vencido, erro) — nunca cor de marca,
coluna ou navegação. Âmbar é só aviso, verde só sucesso, azul só informação.

| Token | Claro | Escuro | Uso |
| --- | --- | --- | --- |
| `--background` | `#f2f5f4` | `#0c1211` | fundo da página |
| `--surface` | `#ffffff` | `#151d1b` | cards, sidebar, modais |
| `--foreground` | `#17211f` | `#e6efec` | texto principal (grafite) |
| `--muted` | `#52615d` | `#a3b5b0` | texto secundário |
| `--primary` | `#0f766e` | `#2dd4bf` | ação principal, links, ativo |
| `--primary-hover` | `#115e59` | `#5eead4` | hover da ação principal |
| `--on-primary` | `#ffffff` | `#04211c` | texto sobre o primário |
| `--accent` | `#134e4a` | `#99f6e4` | apoio da marca |
| `--success` | `#15803d` | `#4ade80` | resolvido, online, sucesso |
| `--warning` | `#b45309` | `#fbbf24` | aguardando, SLA em risco |
| `--info` | `#0369a1` | `#38bdf8` | informação, coluna "a fazer" |
| `--danger` | `#b91c1c` | `#f87171` | perigo: excluir, erro, SLA vencido |
| `--on-danger` | `#ffffff` | `#2a0a0a` | texto sobre o perigo |
| `--border` | `#d3ddda` | `#2a3734` | bordas e divisores |

Contrastes medidos (WCAG): texto principal 15,0:1 (claro) e 16,1:1
(escuro); texto secundário 6,5:1 / 8,0:1; botão primário 5,5:1 / 9,1:1;
perigo, aviso, sucesso e informação todos acima de 5,0:1 nos dois temas.

## Regras de uso

- Ícones: **uma biblioteca só, `lucide-react`**. Nada de emoji/Unicode como
  ícone.
- Texto em **pt-BR acentuado**, glossário único: **chamado** (não ticket),
  **analista** (não operador), **cliente** (empresa), **solicitante**
  (pessoa que pediu), **código da empresa** (não KEY).
- Menu só mostra o que existe; rota antiga de placeholder redireciona.
- Acessibilidade mínima: foco visível global, alvos de 40px+, labels em
  todos os campos, modal com Esc/foco preso/foco devolvido, linha de
  chamado operável por teclado, confirmação de exclusão própria.
- Estados vazios e de erro sempre com uma ação (abrir chamado, baixar o
  agente, limpar filtros, tentar de novo) e sem detalhe interno
  (URL de API, Swagger, instrução de build não aparecem para o cliente).
