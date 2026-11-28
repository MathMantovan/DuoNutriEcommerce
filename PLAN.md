# DuoNutri — Plano: backend central + web e-commerce + web admin (v2)

## Context

O repo atual é um **protótipo visual de página única** (`index.html`, `script.js`, `styles.css`, `assets/`): sem backend, sem dados estruturados, sem checkout. Os 8 produtos (`DN-001…DN-008`) são HTML estático (`index.html:139-282`).

Esse site será o e-commerce final. A DuoNutri usa o **Bling** (ERP) que distribui para Mercado Livre, Shopee, Amazon e TikTok. Objetivo: MVP **pequeno porém escalável** — um backend central, um banco, duas webs (loja e admin), integração com a API do Bling. Referência de organização: dotnet/eshop, sem microserviços.

### Descoberta importante: o `DuoNutriDash` já é ~70% do backend/admin
Repo `MathMantovan/DuoNutriDash` (1 commit, "Painel de vendas, estoque e financeiro (Bling)"): **.NET 9 + EF Core + Postgres 16 + Hangfire + React 19/Vite/TanStack/Recharts/Tailwind**, todas as fases do seu PLAN.md implementadas, testado com Testcontainers/fixtures, **nunca contra a API real do Bling**. Tem:
- `Painel.Core` (entidades, `MargemCalculator`), `Painel.Infra` (cliente Bling v3 com OAuth + rate limit 3 req/s + Polly, `SyncService`, `FinanceiroService`, `MargemService`, `MovimentacaoService`, `VendaDiretaService`, importadores xlsx ML/TikTok), `Painel.Api` (Minimal APIs, cookie auth).
- Telas: Visão geral, Estoque, Movimentações, Vendas diretas, Pedidos, Financeiro, Margem, Importações, Configurações.
- Jobs: canais (diário), produtos (hora), pedidos (10 min), estoque (15 min); escrita de estoque no Bling atrás de `BLING_READ_ONLY=true`.

**Isso casa com o modelo do Dash (Bling mestre).**

**Decisão do plano: não recomeçar — o Dash vira a base do módulo Admin/Financeiro/Bling do backend único**, e o catálogo/loja/checkout são adicionados ao lado. Isso muda o plano: o admin web **evolui o front do Dash** (não é novo).

### Decisões do usuário
- **Fonte da verdade (revisado após avaliação de risco): o BLING** para SKU, saldo de estoque, pedidos de todos os canais e NF-e. O banco/admin é mestre só de **vitrine** (descrição, fotos, slug, SEO, publicar), **preço da loja** e **financeiro/margem**. A loja vende com base no estoque do Bling.
- **Alternativa descartada — desligar o Bling e integrar ML/Shopee/Amazon/TikTok direto**: 4 integrações com aprovação de app, OAuth, anúncios, pedidos, etiquetas, devoluções + emissão de NF-e própria = meses de trabalho e manutenção, sem ganho para o cliente. Reavaliar só se o Bling virar gargalo de custo/limite.
- Pagamento: **somente Mercado Pago** (Pix + cartão) + pedido no Bling.
- VPS único com Docker Compose; **PostgreSQL** único; .NET 10 + Hangfire; React.

### Resposta: “por que Next.js na loja?”
Só por SEO (páginas de produto indexáveis com SSR/ISR). Mas custa um runtime Node a mais e outro padrão de deploy — pouco justificável para um catálogo de dezenas de SKUs e equipe pequena. **Revisado: loja em Vite + React (mesma stack do admin e do Dash)**, servida como estáticos pelo Caddy, com **pré-renderização das páginas de produto/categoria no build** (re-gerado por job/webhook quando o catálogo muda) + meta tags/Open Graph/sitemap. Se SEO virar prioridade e isso não bastar, migrar para Next.js é um passo isolado (a API não muda).

## Arquitetura

Monólito modular .NET 10, 1 processo/1 deploy. Rotas: `/api/store/*` (público: catálogo + checkout + webhook MP) e `/api/admin/*` (auth). Hangfire (Postgres) no mesmo processo.

```
 Cliente ─► web-store (Vite/React, estático) ─┐
                                              ├─► DuoNutri.Api (.NET 10) ─► PostgreSQL
 Equipe ──► web-admin (Vite/React, = Dash) ───┘     ├─ Hangfire
                                                    ├─► Mercado Pago (webhook ◄─)
                                                    └─► Bling API v3 (OAuth2; polling + webhooks)
                                                              └─► ML / Shopee / Amazon / TikTok
```

### eShop: o que pegar / não pegar (alinhado aos princípios do Dash: “sem CQRS/MediatR/camadas extras”)
Pegar: AppHost+ServiceDefaults (Aspire) para dev local, Minimal APIs por feature (`MapGroup`), entidades ricas no Core, EF config por entidade, testes com Testcontainers, OpenTelemetry/health checks. Não pegar: microserviços, RabbitMQ, Redis, YARP, Identity Server, MediatR.

## Estrutura (monorepo — consolidando o Dash)

```
src/
  DuoNutri.AppHost / ServiceDefaults     # Aspire (dev)
  DuoNutri.Core/          # ← Painel.Core + Catalog, Orders(checkout), Payments
  DuoNutri.Infra/         # ← Painel.Infra (Bling, Sync, Financeiro, Margem, Importações) + MercadoPago, Storage
  DuoNutri.Api/           # ← Painel.Api + Features/{Catalog,Checkout,Payments}
tests/                    # ← testes do Dash + novos
web/
  admin/                  # ← web/ do Dash (React 19/Vite/Tailwind) + telas de catálogo
  store/                  # Vite/React: evolução do site atual
  packages/               # ui, api-client (OpenAPI)
deploy/  (compose, Caddy, backup.sh do Dash)   legacy/ (protótipo atual)   .github/workflows
```
Migração do Dash: copiar o código mantendo histórico (subtree/PR), subir `net9.0` → `net10.0` e pacotes, renomear namespaces `Painel.*` → `DuoNutri.*`. Após isso o repo `DuoNutriDash` fica arquivado.

## Modelo de dados — o que já existe vs. o que falta

**Reaproveitado do Dash:** `Produto` (bling_id, sku, nome, preco_custo, estoque_minimo), `estoque_saldos`, `movimentacoes`, `Canal`, `Pedido`/`pedido_itens`, `pedido_financeiro` (comissão, tarifas, impostos…), `canal_taxas`, `embalagem_custos`, `Categoria`/`Lancamento` (financeiro), `importacoes`, `sync_estado`, `bling_tokens`.

**Novo para o e-commerce:**
- `Produto` do Dash = **SKU** (`DN-xxx`, espelho do Bling); ganha EAN, peso/dimensões, sabor/tamanho.
- `catalog_products` (slug, nome, descrição, marca, SEO, categoria de vitrine, publicado) agrupa SKUs; `sku_storefront` (preço da loja, preço “de”, `safety_stock`); `product_images`. **Estoque e cadastro do SKU vêm do Bling (cache em `estoque_saldos`).**
- `Pedido` ganha `origem=Loja` (o Dash tem `Bling`/`Local`), `Customer` (convidado), endereço, `Payment` (MP id, status, método), reserva de estoque (`reserved` + expiração).
- `AdminUser`: Dash tem 1 usuário/cookie → migrar para ASP.NET Identity (roles) quando houver 2º usuário; MVP pode manter o modelo do Dash + rate limit no login.

## Fluxos (Bling = único escritor de estoque)

1. **Novo SKU**: admin cria → `POST /produtos` no Bling (job) → salva `bling_id`; ficha de vitrine (fotos/descrição/SEO) fica só no nosso banco. SKU criado direto no Bling entra via sync de produtos (já existe).
2. **Estoque**: o admin não “seta” número próprio — **envia comando ao Bling** (`POST /estoques`, E/S/B; já existe em `MovimentacaoService` atrás de `BLING_READ_ONLY`) e o saldo local é cache atualizado pela resposta + sync (15 min) + webhook `estoques` quando disponível. Confirmar na doc se `B` = balanço absoluto.
3. **Estoque exibido na loja** = `saldo Bling − estoque de segurança do SKU − reservas abertas (pedidos não pagos)`.
4. **Checkout**: valida carrinho (localStorage) → reserva (expira) → **Mercado Pago** (Pix Payments API; cartão Bricks) → webhook MP (`x-signature`, idempotência) → `Paid` → **re-checa saldo no Bling** → `CreateBlingOrder` (Bling baixa estoque e emite NF-e) → libera reserva. Se faltar saldo na checagem final: estorno MP automático + aviso ao cliente.
5. **Marketplaces**: pedidos chegam via `SyncService` do Dash (polling 10 min; webhook Bling depois como otimização). Bling já baixou o estoque; nós só espelhamos.
6. **Financeiro/margem**: Dash; pedidos da Loja entram com taxa real do MP em `pedido_financeiro` (nova origem `Gateway`).

> **Risco residual (aceito):** janela de ~10–15 min entre uma venda de marketplace e a loja enxergar o novo saldo → mitigada por estoque de segurança, webhook `estoques`, reserva e re-checagem final. **Sem reconciliação noturna complexa** (não há dois mestres); basta um alerta de divergência cache × Bling.
> **Reverso:** se um dia desligar o Bling, a camada `IStockProvider` (Bling hoje) permite trocar por estoque próprio sem mexer na loja.

## Correções a trazer do Dash (riscos que a análise encontrou)
1. Cancelamento por substring `"cancel"` + `SituacaoCanceladaIds=[12]` frágil → mapear **situações do Bling por id** em tabela configurável, validar na 1ª conexão.
2. Sync pula o detalhe do pedido se situação/total não mudaram (itens/frete/desconto mudam sem ser vistos) → usar `dataAlteracao` + comparar hash do detalhe ou rebuscar pedidos recentes (ex.: 7 dias).
3. Estimativa de taxas só gravada no sync; mudar `canal_taxas` não recalcula → job/botão “recalcular estimados” + taxa fixa **por item** para ML.
4. **Dupla contagem de custo**: caixa (compra de estoque) + CMV na margem → separar claramente **Caixa** (regime de caixa) e **Resultado/DRE** (CMV por competência); receita no caixa só no repasse (`ValorLiquidoRecebido` gerar lançamento de recebimento).
5. CMV usa último custo, sem histórico → guardar **custo por entrada (lote/custo médio ponderado)** ou snapshot de custo no `pedido_itens`.
6. Frete cobrado do cliente e `DescontoPlataforma` fora da margem; reembolso fora do lançamento de taxas → incluir.
7. Canais/categorias por string → chave estável (código de canal).
8. **Segurança**: tokens do Bling em texto puro (→ Data Protection/cifrar); `.env.example` tem senhas reais (`POSTGRES_PASSWORD`, `Admin__Password`) → trocar e **rotacionar**; sem rate limit de login; sem CORS/prod do front; venda direta sem validação de saldo negativo.
9. Falta: parsers Amazon/Shopee (aguardam relatórios reais), contas a pagar/receber com vencimento, DRE formal.

## Mercado Pago (único gateway)
`IPaymentGateway` com 1 implementação `MercadoPagoGateway`: criar pagamento Pix (QR/copia-e-cola, expiração) e cartão (token do Bricks, parcelamento), consultar pagamento, reembolso, webhook `payment` com validação de assinatura e `X-Idempotency-Key`. Credenciais de teste/sandbox primeiro. **Confirmar na doc atual** do MP: fluxo Bricks vs Checkout Pro, taxas e campos de parcelamento.

## Segurança e operação
HTTPS via Caddy; segredos só em env; Data Protection p/ tokens; rate limit em endpoints públicos e login; validação de assinatura dos webhooks; backup diário (`backup.sh` do Dash → destino externo); Hangfire dashboard só autenticado; LGPD mínimo.

## Fases

| Fase | Entrega | Pronto quando |
|---|---|---|
| **0 — Consolidação** | Trazer Dash para este repo, .NET 9→10, namespaces, AppHost/compose com **front no compose**, CI, `CLAUDE.md`, protótipo → `legacy/`; corrigir segurança (#8) | Admin do Dash roda no novo repo; CI verde |
| **1 — Conexão real Bling (read)** | Autorizar OAuth, validar endpoints/situações/rate limit, corrigir itens 1–2; rodar sync real | Pedidos/estoque reais no painel |
| **2 — Catálogo** | Ficha de vitrine + CRUD no admin (imagens, preço, SEO, estoque de segurança), criar SKU no admin → Bling (`POST /produtos`), seed dos 8 SKUs | SKU criado no admin existe no Bling e na vitrine |
| **3 — Loja** | Port do protótipo p/ Vite/React (home, categoria, produto, carrinho), prerender + SEO | Catálogo da loja vem da API |
| **4 — Checkout MP + pedidos** | Reserva, MercadoPago, webhook, `CreateBlingOrder`, e-mails | Compra sandbox ponta a ponta |
| **5 — Escrita no Bling** | Liberar `BLING_READ_ONLY=false` (SKU piloto → todos): comandos de estoque, webhook `estoques`, alerta de divergência | Ajuste no admin reflete no Bling e na loja |
| **6 — Financeiro v2** | Itens 3–6 (DRE, caixa x resultado, custo por lote, recebimentos), taxas MP | Resultado reconcilia com caixa |
| **7 — Go-live** | Deploy VPS, backup, monitoramento, DNS; trocar placeholders `[ ]` e fotos provisórias | Publicado |

Fora do MVP: contas de cliente, cupons, frete por transportadora (tabela fixa/Melhor Envio depois), múltiplos depósitos, integração direta com marketplaces, multiusuário avançado.

## Status de implementação (atualizado)

Todas as fases do plano foram implementadas no código. **Legenda:** ✅ verificado automaticamente/no navegador · ⚠️ implementado mas **não validado contra o serviço real** (precisa de credenciais/conta).

| Fase | Estado | Evidência / pendência |
|---|---|---|
| 0 — Consolidação | ✅ | Dash trazido, .NET 10, namespaces `DuoNutri.*`, protótipo em `legacy/`, CI, `CLAUDE.md`. 17+52 testes herdados passando. |
| 1 — Segurança e correções do Dash | ✅ | Tokens do Bling cifrados (AES-GCM), rate limit no login, sync rebusca detalhe, cancelamento por id, `.env.example` sem senhas reais. ⚠️ OAuth/endpoints do Bling **nunca testados na API real** (herança do Dash; ver `docs/DEPLOY.md` §3). |
| 2 — Catálogo | ✅ / ⚠️ | CRUD, SKU→Bling, vitrine pública, upload; validado em Postgres real (migrations do zero + HTTP). ⚠️ `POST /produtos` do Bling com campos mínimos — confirmar na conta real. |
| 3 — Loja | ✅ | Vite+React: home, categoria, produto, carrinho, abertura 3D (WebGL portado); E2E Playwright; prerender de SEO (meta/OG/JSON-LD/sitemap) gerado a partir da API. |
| 4 — Checkout | ✅ / ⚠️ | Pix ponta a ponta no navegador com gateway **fake**; reserva sob lock (teste de corrida: 1 vence; sem o lock 7–8 de 8 passam); webhook idempotente; estorno automático sem estoque; pedido→Bling. ⚠️ **Mercado Pago real (Pix/cartão/Bricks/assinatura do webhook) nunca foi chamado** — validar em sandbox. ⚠️ `POST /pedidos/vendas` do Bling a confirmar. |
| 5 — Escrita no Bling | ✅ / ⚠️ | Piloto por SKU (`BLING_SKUS_PILOTO`), alertas de divergência, webhook assinado. ⚠️ Formato real do payload do webhook do Bling e semântica de `operacao=B` a confirmar. |
| 6 — Financeiro v2 | ✅ | CMV histórico (custo gravado no item), frete cobrado na margem, taxa fixa por item, recálculo de estimados, reembolso no lançamento de taxas, **DRE por competência** (sem dupla contagem com compras de estoque). Validado em Postgres. |
| 7 — Go-live | ⚠️ | Dockerfile (.NET 10), Caddy (loja só vê rotas públicas), compose com prerender e backup, `docs/DEPLOY.md`. `docker compose config` válido, **mas as imagens não foram construídas** (sem daemon Docker no ambiente de desenvolvimento) e o Caddyfile não foi executado. |

### Fora do que foi feito (continua em aberto)
- Receita no caixa apenas no **repasse** do marketplace (hoje o caixa lança na data do pedido); contas a pagar/receber com vencimento.
- Parsers de relatório da Amazon e da Shopee (dependem de relatórios reais).
- Cálculo de frete por CEP/transportadora (hoje valor fixo configurável).
- Contas de cliente, cupons, avaliações; newsletter é só visual.
- Fotos próprias, textos institucionais, CNPJ e política de privacidade.

## Reaproveitar do repo atual
`styles.css` + CSS inline → estilos da loja; `startGL` (abertura 3D) → componente React; `assets/logo-*`; SKUs/categorias (`proteina|creatina|pre|vitamina`) → seed.

## Verificação
- Testes do Dash (xUnit + Testcontainers) migrados e verdes em .NET 10; novos: reserva/baixa, checkout com gateway fake, assinatura/idempotência do webhook MP, jobs Bling com WireMock (429, token expirado).
- E2E manual: AppHost → criar SKU no admin → aparece na loja e no Bling → compra sandbox MP → pedido no admin/financeiro e no Bling → pedido de marketplace entra via sync e baixa estoque. Playwright loja→checkout.
- CI: `dotnet test`, `pnpm -r build/test`, lint.

## Pontos em aberto
1. Doc atual do Bling v3 (escopos, `/estoques` operação `B`, `dataAlteracaoInicial`, webhooks, limites) — nunca validado no Dash.
2. Frete (Correios/Melhor Envio/tabela) — define campos de peso/dimensão.
3. Relatórios reais Amazon/Shopee; fotos próprias e dados institucionais/CNPJ.
4. Confirmar: migrar o Dash por cópia com histórico (recomendado) ou manter repos separados com pacote compartilhado.
