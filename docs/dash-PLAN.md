# Plano: Painel de Vendas e Estoque Multicanal (Bling)

> Plano de implementação para o Claude Code. Siga as fases **em ordem**, termine cada uma com o build verde e os testes passando, e pare ao final de cada fase para revisão.

## 1. Contexto

Loja de suplementos que vende em **Amazon, Mercado Livre, TikTok Shop e Shopee**. O **Bling ERP** já centraliza os pedidos desses canais e emite as NF-e. Hoje o controle de estoque, vendas do dia/semana, entradas/saídas **e o financeiro** é feito **à mão em planilhas**.

**Planilha atual da cliente** (`DuoNutri - Controle Financeiro 2026.xlsx`), que o sistema deve substituir:
- **Resumo Financeiro:** receitas, despesas, saldo, margem líquida, ticket médio, totais por categoria e fluxo de caixa mensal de 2026.
- **Lançamentos:** fluxo de caixa manual (data, tipo Entrada/Saída, descrição, fornecedor/cliente, valor, status, observações).
- **Mercado Livre e TikTok:** relatórios dos marketplaces colados à mão, com as taxas de cada venda (tarifa de venda, tarifa e custo de envio, reembolsos, comissão, ICMS DIFAL, afiliados) mais as **despesas de embalagem digitadas por dia**.
- Categorias usadas: Venda Direta/WhatsApp, TikTok, Mercado Livre, Reembolso/Estorno, Aporte de Sócio, Outras Entradas; Compra de Mercadorias, Embalagens, Fretes, Taxas e Comissões, Marketing, Impostos/MEI, Despesas Fixas, Pró-labore, Outras Despesas.
- Observações: a planilha só tem abas de ML e TikTok, mas a cliente **também vende na Amazon e na Shopee**; **vende fora dos marketplaces** (WhatsApp/venda direta), e essas vendas **não estão no Bling**; e o ticket médio está quebrado (`#REF!`).

**Objetivo:** um sistema web interno que:
1. Sincroniza automaticamente pedidos, produtos e estoque do Bling (API v3) para um Postgres local.
2. Mostra um painel consolidado: vendas do dia/semana/mês, faturamento por canal, produtos mais vendidos e alertas de estoque baixo.
3. Permite registrar **entradas de mercadoria e ajustes de estoque** em uma tela, gravando no Bling (o Bling continua sendo a **fonte única do estoque**).
4. Calcula a **margem líquida real por canal e por produto** (receita menos taxas do marketplace, frete, embalagem e custo da mercadoria).
5. Controla o **fluxo de caixa** (entradas e saídas por categoria, resultado mensal), incluindo vendas diretas e despesas que não vêm do Bling.
6. Registra **vendas diretas (WhatsApp)** e o **custo das mercadorias** dentro do próprio sistema, já que nenhum dos dois existe no Bling.
7. Aceita **importação dos relatórios** de Mercado Livre, TikTok, Amazon e Shopee (xlsx/csv) como fonte das taxas reais e como alternativa quando o Bling não trouxer o dado.

**Princípio:** simples e direto. Nada de microsserviços, CQRS, MediatR, event sourcing ou camadas extras. Um único backend, um front, um banco.

## 2. Stack

| Camada | Tecnologia |
|---|---|
| Backend | ASP.NET Core (.NET 9 ou a LTS mais recente), Minimal APIs ou Controllers |
| Jobs | Hangfire + `Hangfire.PostgreSql` (painel em `/hangfire`) |
| Banco | PostgreSQL 16 + EF Core (`Npgsql.EntityFrameworkCore.PostgreSQL`), migrations |
| HTTP resiliente | `HttpClient` tipado + `Microsoft.Extensions.Http.Resilience` (Polly) |
| Frontend | React + Vite + TypeScript, TanStack Query, TanStack Table, Recharts, Tailwind |
| Infra | Podman Compose (`podman compose`, arquivo `docker-compose.yml`; postgres + api; front servido pelo Vite em dev) |
| Testes | xUnit + FluentAssertions; Testcontainers para Postgres nos testes de integração |

## 3. Estrutura do repositório

```
/
├── src/
│   ├── Painel.Api/          # ASP.NET Core: endpoints, Hangfire, DI, auth OAuth do Bling
│   ├── Painel.Core/         # entidades e regras (sem dependência de infra)
│   └── Painel.Infra/        # EF Core (DbContext, migrations), BlingClient, jobs de sync
├── tests/
│   ├── Painel.Core.Tests/
│   └── Painel.Infra.Tests/
├── web/                     # React (Vite)
├── docker-compose.yml
├── .env.example
└── README.md
```

## 4. API do Bling (v3): o que precisa saber

> **Antes de implementar o client, consulte a documentação oficial em https://developer.bling.com.br** e confirme os nomes de endpoints, os parâmetros de filtro, os limites de requisição e a validade dos tokens. Os itens abaixo são o ponto de partida, não a verdade final.

- **Autenticação:** OAuth 2.0 (authorization code). É preciso registrar um app no Bling em *Central de Extensões → Área do integrador* para obter `client_id`, `client_secret` e configurar o *link de redirecionamento* (um só por app).
  - Base de auth: `https://www.bling.com.br/Api/v3/oauth/authorize` e `/oauth/token`.
  - Base da API: `https://api.bling.com.br/Api/v3`.
  - O access token expira em poucas horas; o **refresh token muda a cada renovação**, então sempre persista o novo.
- **Não há sandbox:** tudo bate em produção. Por isso: modo somente leitura por padrão (ver Fase 5) e cuidado com escrita.
- **Rate limit:** há limite por segundo e por dia; o estouro retorna **HTTP 429**. Implemente um limitador e retry com backoff.
- **Endpoints relevantes (confirmar na doc):**
  - `GET /pedidos/vendas` (lista, paginada, com filtros de data) e `GET /pedidos/vendas/{id}` (detalhe com itens e loja/canal)
  - `GET /produtos` e `GET /produtos/{id}`
  - `GET /estoques/saldos` (saldo por produto) e `POST /estoques` (lançar entrada/saída/balanço)
  - `GET /canais-venda` (para mapear o ID da loja para o nome do marketplace)
  - Financeiro (confirmar na doc se existem e o que devolvem): contas a pagar/receber (`/contas/pagar`, `/contas/receber`) e taxas por pedido. **Não assuma** que o Bling traz comissão e frete reais de cada marketplace; se não trouxer, a fonte dessas taxas são os relatórios importados (Fase 6) e o cadastro de % por canal.
- **Webhooks:** existem, mas exigem URL pública. Como o sistema roda local, **use polling incremental** e deixe o webhook como melhoria futura.

## 5. Modelo de dados (Postgres)

```
bling_tokens        (id, access_token, refresh_token, expires_at, updated_at)   -- uma linha só
canais              (id, bling_loja_id UNIQUE, nome, tipo)                      -- Amazon, ML, Shopee, TikTok...
produtos            (id, bling_id UNIQUE, sku, nome, preco_custo, estoque_minimo, ativo, atualizado_em)
                     -- preco_custo é cadastrado NO SISTEMA (o Bling não tem); o sync de produtos nunca o sobrescreve
estoque_saldos      (produto_id PK, saldo, atualizado_em)
pedidos             (id, bling_id UNIQUE NULL, origem [bling|local], numero, numero_loja, canal_id, data, situacao,
                     total_produtos, total_frete, total_desconto, total, atualizado_em_bling, sincronizado_em)
pedido_itens        (id, pedido_id, produto_id NULL, sku, descricao, quantidade, valor_unitario, desconto)
movimentacoes       (id, produto_id, tipo [entrada|saida|ajuste], quantidade, custo_unitario NULL,
                     observacao, criado_em, criado_por, bling_sync_status [pendente|ok|erro], bling_erro NULL)
sync_estado         (recurso PK, ultima_execucao_ok, cursor_data)               -- controle do polling incremental

-- Financeiro (Fases 6 e 7)
pedido_financeiro   (pedido_id PK, comissao, tarifa_envio, custo_envio, taxa_parcelamento, impostos,
                     afiliados, reembolso, desconto_plataforma, valor_liquido_recebido,
                     origem [bling|relatorio|estimado], importacao_id NULL)
canal_taxas         (canal_id PK, comissao_pct, taxa_fixa, imposto_pct)         -- estimativa quando não há dado real
embalagem_custos    (id, data, canal_id NULL, valor, observacao)                -- despesa de embalagem por dia/canal
categorias          (id, nome, tipo [entrada|saida], ativa)                     -- as categorias da planilha como seed
lancamentos         (id, data, categoria_id, tipo [entrada|saida], descricao, contraparte, valor,
                     status [pago|pendente|cancelado], observacao, pedido_id NULL, origem [manual|bling|importacao])
importacoes         (id, canal_id, arquivo, hash UNIQUE, linhas_lidas, linhas_ok, linhas_erro, criado_em, criado_por)
```

Regras:
- Pedidos `origem = local` (venda direta/WhatsApp) têm `bling_id` nulo, são criados no sistema e nunca são tocados pelo sync. Eles entram nos totais de venda, no canal "Venda Direta/WhatsApp".
- Upsert **sempre pelo `bling_id`**, para que o sync seja idempotente.
- Valores monetários em `numeric(12,2)`; datas em `timestamptz`, exibidas em `America/Sao_Paulo`.
- Pedidos cancelados ficam no banco, com a `situacao` preservada, e são excluídos dos totais de venda.
- **Margem líquida do pedido** = total dos produtos − comissão/tarifas − frete pago pela loja − impostos − afiliados − reembolsos − embalagem rateada − custo da mercadoria (`produtos.preco_custo` × quantidade). Dado real (`bling`/`relatorio`) tem prioridade sobre `estimado`; o painel sempre mostra qual é a origem.
- Reembolso/estorno reduz a receita do período em que ocorreu e fica rastreável ao pedido.
- Importação de relatório é idempotente: o `hash` do arquivo e a chave do pedido evitam duplicar linhas.

## 6. Fases

### Fase 0: Esqueleto
- [x] Criar a solution, os três projetos de `src/`, os projetos de teste e o `web/` com Vite + React + TS.
- [x] `docker-compose.yml` com Postgres 16 (volume nomeado) e a API.
- [x] `.env.example` com `BLING_CLIENT_ID`, `BLING_CLIENT_SECRET`, `BLING_REDIRECT_URI`, `ConnectionStrings__Default` e `BLING_READ_ONLY=true`.
- [x] Health check em `GET /health`.
- [x] README com como subir (`podman compose up`, `dotnet run`, `npm run dev`).
- **Pronto quando:** `podman compose up` sobe o banco, a API responde `/health` e o front abre uma página em branco consumindo `/health`.

### Fase 1: Banco e domínio
- [x] Entidades em `Painel.Core` conforme a seção 5.
- [x] `AppDbContext` + configurações + migration inicial em `Painel.Infra`.
- [x] Aplicar as migrations automaticamente no startup (só em Development).
- [x] Seed opcional de dados fictícios (flag `SEED_FAKE_DATA=true`) para desenvolver o front sem o Bling.
- **Pronto quando:** as migrations rodam e o seed popula pedidos de exemplo nos 4 canais.

### Fase 2: Autenticação OAuth com o Bling
- [x] `GET /auth/bling/login` → redireciona para o authorize do Bling com `state` aleatório (validar no callback).
- [x] `GET /auth/bling/callback` → troca o `code` por tokens e salva em `bling_tokens`.
- [x] `BlingTokenService`: devolve um access token válido e renova automaticamente quando faltam menos de 5 min para expirar; persiste o refresh token novo; usa lock (`SemaphoreSlim`) para evitar renovações concorrentes.
- [x] `GET /auth/bling/status` → informa se está conectado e quando o token expira.
- [x] **Nunca** logar tokens nem o client secret.
- **Pronto quando:** o fluxo completo funciona manualmente e há teste unitário da renovação (com `HttpMessageHandler` fake).

### Fase 3: BlingClient
- [x] `HttpClient` tipado `BlingClient` com um `DelegatingHandler` que injeta o Bearer token.
- [x] Resiliência: rate limiter (comece com ~3 req/s, configurável), retry com backoff exponencial + jitter em 429/5xx, timeout por requisição.
- [x] DTOs para pedidos, itens, produtos, saldos e canais (só os campos usados).
- [x] Paginação genérica (`IAsyncEnumerable<T>` iterando páginas até vir vazia).
- [x] Em 401: renovar o token uma vez e repetir a chamada.
- **Pronto quando:** os testes com respostas JSON gravadas (fixtures) passam para listagem, paginação, 429 e 401.

### Fase 4: Jobs de sincronização (Hangfire)
- [x] Configurar o Hangfire com storage Postgres e o painel em `/hangfire` (restrito a localhost).
- [x] `SyncCanaisJob`: diário.
- [x] `SyncProdutosJob`: a cada 1 h, incremental pela data de alteração.
- [x] `SyncPedidosJob`: a cada 10 min, incremental usando `sync_estado.cursor_data` com uma **janela de sobreposição de 1 dia** (pedidos mudam de situação depois de criados). Upsert de pedido + itens.
- [x] `SyncEstoqueJob`: a cada 15 min, atualiza `estoque_saldos`.
- [x] `[DisableConcurrentExecution]` em cada job para não rodar duas vezes em paralelo.
- [x] Endpoint `POST /sync/{recurso}` para disparo manual (botão "Sincronizar agora" no front).
- [x] Logar o resumo de cada execução (quantos inseridos/atualizados, duração).
- **Pronto quando:** com o Bling conectado, os pedidos dos últimos 90 dias são importados na primeira carga e as execuções seguintes trazem só as mudanças.

### Fase 5: Escrita de estoque (entradas e ajustes)
- [x] `POST /movimentacoes`: grava localmente com status `pendente` e enfileira um job do Hangfire que lança no Bling (`POST /estoques`).
- [x] Sucesso → `ok`; falha → `erro` + mensagem, com retry automático do Hangfire.
- [x] Respeitar `BLING_READ_ONLY=true`: nesse modo a movimentação é salva, mas **não** é enviada ao Bling (status `pendente`), e o front mostra um aviso.
- [x] Após o envio, re-sincronizar o saldo daquele produto.
- **Pronto quando:** uma entrada registrada no painel aparece no saldo do Bling e volta corretamente no próximo sync.

### Fase 6: Importação dos relatórios de marketplace
- [x] `POST /importacoes/{canal}` recebe o xlsx/csv exportado do Mercado Livre ou do TikTok (as colunas são as das abas "Mercado Livre" e "TikTok" da planilha da cliente).
- [x] Parser por canal, com mapeamento de colunas em um único lugar e validação do cabeçalho (erro claro se o layout do marketplace mudar).
- [x] Casar cada linha com o pedido já sincronizado (pelo `numero_loja`/id do pedido no marketplace); linhas sem correspondência ficam listadas para revisão, sem descartar.
- [x] Gravar as taxas em `pedido_financeiro` com `origem = relatorio` e registrar a `importacoes`.
- [x] Pré-visualização antes de confirmar (quantas linhas casaram, quantas não, total de taxas).
- [x] Cadastro de `canal_taxas` (% de comissão por canal) para estimar a margem dos pedidos sem relatório.
- [x] Cadastro de `embalagem_custos` (por dia/canal), no lugar da coluna digitada na planilha.
- [x] Amazon e Shopee: a cliente vende nos dois, mas a planilha não tem exemplo. **Pedir um relatório real de cada** antes de criar os parsers; faça ML e TikTok primeiro e deixe os dois outros atrás da mesma interface de parser.
- **Pronto quando:** um relatório real de cada canal importa sem duplicar, e o valor líquido recebido de cada pedido confere com o relatório.

### Fase 7: Financeiro (fluxo de caixa e margem)
- [x] Seed de `categorias` com as da planilha (receitas e despesas listadas na seção 1).
- [x] CRUD de `lancamentos` manuais: data, tipo, categoria, descrição, fornecedor/cliente, valor, status e observação (cobre venda direta/WhatsApp, aporte, pró-labore, impostos/MEI, marketing e despesas fixas).
- [x] Lançamentos automáticos de vendas a partir dos pedidos dos canais, sem duplicar com os manuais (`origem` e `pedido_id`). Compras de mercadoria registradas em Movimentações geram a saída correspondente.
- [x] Serviço de cálculo de margem por pedido, produto e canal, conforme as regras da seção 5.
- [x] Resumo financeiro do período: receitas, despesas, saldo, margem líquida, ticket médio, totais por categoria (com % do total) e fluxo mensal. É o que as abas "Resumo Financeiro" e "Lançamentos" calculam hoje.
- [x] Exportação para xlsx (resumo e lançamentos), para a cliente manter uma cópia fora do sistema.
- [x] **Venda direta/WhatsApp:** tela para registrar a venda (data, cliente, itens, valor, forma de pagamento, status). Cria um pedido `origem = local`, gera a entrada no fluxo de caixa e a saída de estoque (movimentação do tipo `saida`, enviada ao Bling respeitando `BLING_READ_ONLY`).
- [x] **Custo da mercadoria:** campo editável de `preco_custo` na tela de Estoque/Produtos, e opção de atualizar o custo ao registrar uma entrada de mercadoria (`custo_unitario`). Produtos sem custo ficam sinalizados e a margem deles aparece como "incompleta".
- Não há histórico a migrar: o sistema começa vazio, com as vendas dos canais vindas do Bling (primeira carga de 90 dias).
- **Pronto quando:** os números do resumo batem com o seed fictício e com uma conferência manual de um mês real.

### Fase 8: Endpoints de leitura do painel
- [x] `GET /dashboard/resumo?de=&ate=` → faturamento, nº de pedidos, ticket médio e itens vendidos, totais e **por canal**, mais a comparação com o período anterior. Inclui também **margem líquida** e indica a parcela baseada em dado estimado.
- [x] `GET /financeiro/resumo?de=&ate=`, `GET /financeiro/fluxo-mensal?ano=` e `GET /financeiro/categorias?de=&ate=`.
- [x] `GET /dashboard/margem?de=&ate=&agrupamento=canal|produto` → faturamento, taxas, custo e margem.
- [x] `GET /dashboard/serie?de=&ate=&agrupamento=dia|semana` → série temporal por canal.
- [x] `GET /dashboard/top-produtos?de=&ate=&limite=10`.
- [x] `GET /estoque` → lista com saldo, estoque mínimo, média de venda diária (30 d) e **dias de cobertura**; filtro "abaixo do mínimo".
- [x] `GET /pedidos?de=&ate=&canal=&situacao=` paginado.
- [x] `PUT /produtos/{id}/estoque-minimo`.
- [x] Consultas agregadas direto no Postgres (LINQ ou SQL); sem cache por enquanto.
- **Pronto quando:** os números batem com o seed fictício (testes de integração com Testcontainers).

### Fase 9: Frontend
Telas (layout simples, responsivo, sidebar):
- [x] **Visão geral:** seletor de período (Hoje / 7 dias / 30 dias / personalizado); cards de KPI (faturamento, margem líquida, pedidos, ticket médio, itens) com variação vs. período anterior; gráfico de linha por canal; barras de faturamento por canal; top 10 produtos.
- [x] **Financeiro:** cards (receitas, despesas, saldo, margem), tabela por categoria, fluxo mensal do ano, lista de lançamentos com filtro e formulário de novo lançamento, botão de exportar xlsx.
- [x] **Margem:** margem por canal e por produto, com selo "estimado" quando faltar dado real do marketplace.
- [x] **Importações:** upload do relatório por canal, pré-visualização, linhas sem correspondência e histórico.
- [x] **Estoque:** tabela ordenável e filtrável, com destaque para itens abaixo do mínimo e edição inline do estoque mínimo.
- [x] **Movimentações:** formulário de entrada/ajuste (busca de produto por SKU/nome) e histórico com o status de envio ao Bling.
- [x] **Pedidos:** lista filtrável por canal, situação e período.
- [x] **Configurações:** status da conexão com o Bling (botão "Conectar"), última sincronização de cada recurso e botão "Sincronizar agora".
- Valores em BRL (`Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' })`) e datas em pt-BR.
- Uma cor fixa por canal, usada em todos os gráficos.
- **Pronto quando:** todas as telas funcionam com o seed fictício e com dados reais.

### Fase 10: Acabamento
- [x] Autenticação simples para o painel: **um único usuário (a administradora)**, usuário/senha em config com hash, sem Identity completo, já que ele expõe dados de faturamento.
- [x] Backup: serviço no Compose (ou script) rodando `pg_dump` diário com retenção de 7 dias.
- [x] Logs estruturados (Serilog) em console e arquivo.
- [x] README final: como registrar o app no Bling, configurar o `.env`, conectar e operar.

## 7. Fora do escopo (por enquanto)
- Webhooks do Bling (exigem URL pública).
- Conciliação bancária e emissão de NF-e (o Bling já emite).
- Contas a pagar/receber com vencimento e alertas (o `status` do lançamento cobre o básico).
- Importação de histórico anterior ao sistema (a cliente não tem).
- Deploy em nuvem (o Compose já deixa isso fácil depois).
- Multiusuário com permissões.

## 8. Regras para o Claude Code
- Pare ao final de cada fase e mostre um resumo do que foi feito e de como testar.
- Não invente campos da API do Bling: em caso de dúvida, consulte a doc oficial ou pergunte.
- Nenhum segredo no repositório; use `.env` (no `.gitignore`).
- Mantenha a simplicidade: se algo parecer precisar de uma nova camada/abstração, pergunte antes.
- Commits pequenos, um por item relevante, com mensagens em português.
- Valores de taxa e margem nunca são "chutados": todo número mostra se veio do Bling, de relatório ou de estimativa.

## 9. Decisões já tomadas com a cliente
1. Vende em Amazon, Mercado Livre, TikTok Shop e Shopee, além de venda direta por WhatsApp.
2. Não há histórico de lançamentos a migrar.
3. O custo da mercadoria não está no Bling: é cadastrado e editado no próprio sistema.
4. Só a administradora usa o sistema: um único usuário, sem permissões por perfil.
5. A venda por WhatsApp não é registrada no Bling: é registrada no sistema (Fase 7).

## 10. Ainda em aberto
- Relatórios reais de exemplo da Amazon e da Shopee (necessários para os parsers da Fase 6).
- Confirmar na doc do Bling se há endpoint para lançar saída de estoque de venda direta sem pedido (senão, usar `POST /estoques` como ajuste).

## 11. Status da implementação
Todas as fases (0 a 10) foram implementadas. Ver o [README](README.md) para subir e operar.

Verificado: build; 17 testes do Core e 52 do Infra (token com renovação concorrente, BlingClient com paginação/429/5xx/401, sync idempotente, movimentações com retry, parsers e importação, financeiro, venda direta); a bateria do painel contra **Postgres 16 real** (migration + consultas); API ponta a ponta com curl (login, dashboard, financeiro, exportação xlsx, importação, venda direta); build da imagem com Podman; as 9 telas do front renderizando sem erros no navegador.

**Não verificado (depende de credenciais/dados reais):**
- Chamadas reais à API do Bling (nomes de campos/filtros a confirmar na primeira conexão, ver README).
- Importação com relatórios reais de ML/TikTok (os parsers seguem as colunas da planilha da cliente, mas sem a coluna do número do pedido, que o relatório original traz).
- Parsers de Amazon e Shopee (aguardam relatório de exemplo).
- `podman compose up` completo: a imagem da API e a criação do compose funcionam, mas na VM do Podman desta máquina o netavark falha ao iniciar containers em rede criada pelo compose (erro de nftables). Ver README, “Limitações conhecidas”.
