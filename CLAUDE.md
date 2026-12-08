# DuoNutri — guia para quem mexe neste repositório

Monólito .NET 10 + 1 PostgreSQL + duas SPAs React (loja e admin). O **Bling é a fonte da verdade** de SKU, saldo de
estoque, pedidos de todos os canais e NF-e. Este sistema guarda a vitrine, faz o checkout (Mercado Pago) e o financeiro/margem.
Plano e decisões: `PLAN.md`. Operação/go-live: `docs/DEPLOY.md`.

## Estrutura
- `src/DuoNutri.Core` — entidades e regras puras (sem dependências): margem, estoque da vitrine, slug, CPF.
- `src/DuoNutri.Infra` — EF Core/Npgsql, cliente Bling v3, sync, serviços (Catálogo, Checkout, Financeiro, DRE, Alertas), jobs Hangfire, Mercado Pago.
- `src/DuoNutri.Api` — Minimal APIs, **um arquivo por módulo** (`Endpoints/`). Rotas: `/store/*` público, `/webhooks/*` com assinatura, `/admin/<módulo>/*` autenticadas (cookie).
  Os módulos são `loja`, `estoque`, `vendas`, `financeiro`, `sistema`, mais `inicio` (visão geral). `ShellEndpoints` guarda o que não é de módulo nenhum (`/config`, `/alertas`, `/produtos/busca`); o OAuth do Bling fica em `/auth/bling/*` porque o redirect está registrado fora do repo.
- `src/DuoNutri.AppHost` — Aspire, só para dev local: Postgres → API → admin → loja, cada um esperando o health check do anterior. Produção segue no `docker-compose.yml`.
- `web/admin` (React 19 + Tailwind) — espelha os mesmos módulos: `src/modulos/<módulo>/{paginas,tipos.ts}`, `src/compartilhado/` (componentes e libs de mais de um módulo), `src/app/` (`Layout`, `nav.ts`), `src/paginas/` (visão geral e login). Imports usam o alias `@/`. O menu e as rotas saem de `app/nav.ts`.
- `tests/` — xUnit. `web/store` (React, SEO por prerender), `legacy/` (protótipo original).

## Comandos
```bash
aspire run                                 # dev local completo (Postgres, API :8080, admin :5173, loja :5174)
dotnet build DuoNutri.sln && dotnet test DuoNutri.sln
# Testes de integração em Postgres real (incluem a corrida de estoque; sem a variável eles são pulados):
TEST_PG_CONNECTION="Host=localhost;Username=postgres;Database=dntest" dotnet test DuoNutri.sln
dotnet ef migrations add <Nome> -p src/DuoNutri.Infra -s src/DuoNutri.Api   # sempre que o modelo mudar
cd web/admin && npm ci && npm run dev      # :5173, proxy /api -> :8080
cd web/store && npm ci && npm run dev      # :5174
```
Dev local da API: copie `.env.example` para `.env`; com `SEED_FAKE_DATA=true SEED_VITRINE=true` sobe com dados fictícios.
O gateway de pagamento é o **fake** só em Development (`Pagamentos:Fake`); `POST /store/dev/aprovar/{numero}` aprova um Pix de teste.

## Regras que não podem quebrar
1. **O Bling é o único escritor de estoque.** O admin envia *comandos* (`POST /estoques`); `estoque_saldos` é cache. Nunca decremente saldo localmente.
2. **Estoque exibido na loja** = saldo Bling − estoque de segurança − reservas (`EstoqueVitrine.Disponivel`). O checkout reserva sob `SELECT … FOR UPDATE` (há teste de concorrência — não remova o lock).
3. **Nunca confie no cliente**: preço, frete e total são recalculados no servidor; o estado do pagamento é sempre consultado no gateway (o webhook só dispara a consulta).
4. **Idempotência**: jobs e webhooks podem repetir. Pedido pago cria um único `Pedido`; envio ao Bling é protegido por `BlingStatus`.
5. **Falha fechada**: sem credenciais do Mercado Pago o checkout recusa; webhooks sem segredo são rejeitados fora de Development.
6. **Escrita no Bling é opt-in**: `BLING_READ_ONLY=true` por padrão (o Bling não tem sandbox); libere por SKU com `BLING_SKUS_PILOTO`.
7. **Caixa ≠ resultado**: `Resumo` do Financeiro é caixa (lançamentos); `DRE` é competência (CMV pelo custo gravado no item). Não some os dois.
8. Segredos só em env/`.env` (ignorado pelo git). Tokens do Bling são cifrados com `Security:TokenKey`.
9. Pedido cancelado fica no banco mas sai dos totais (`PedidoQueries.Validos`).
10. **O custo do produto também é do Bling.** `Produto.PrecoCusto` é espelho de `precos.precoCustoMedio` (ou `precoCusto`, quando não há médio) e o admin **não edita**. O sync só grava quando a resposta traz o objeto `precos` — assim uma listagem sem preços não zera o custo de todos; custo `0` conta como sem custo, senão a margem apareceria como 100%. O CMV de um pedido continua usando o custo gravado no item (regra 7); este campo é só o valor atual, usado quando o item não tem.
11. **Login e sessão**: produção exige `Admin__PasswordHash`; `Admin__Password` (texto puro) só vale em Development (`AdminOptions.AceitaSenhaEmTexto`, ligado pelo `Program.cs` e não pelo `.env`), e sem hash o login responde 503. As chaves do cookie persistem em `DataProtection__Pasta` (volume `dpkeys`) para deploy não deslogar ninguém.

## Convenções
- **Módulo é trabalho, não origem do dado.** Um módulo é um trabalho recorrente, com objetos e cadência próprios. Quase tudo nasce no Bling, então agrupar por origem não delimita nada — por isso estoque é módulo e integração não é (virou `sistema`, a sala de máquinas). Feature nova entra no módulo cujo trabalho ela faz, com o prefixo de rota e a pasta do módulo; se não couber em nenhum, o módulo que falta é o que precisa ser discutido, não mais uma rota solta.
- **Módulo pode ser desligado por env**: `Admin__Modulos__<Loja|Estoque|Vendas|Financeiro>=false` (padrão `true`, em `ModulosAdmin`). A API entrega os flags em `/auth/me` e o painel tira menu e rotas do módulo (`App.tsx`, `nav.ts`). É runtime, não `VITE_*` (o admin é compilado dentro da imagem; trocar flag não deve exigir rebuild). **Só esconde a tela, não bloqueia `/admin/<módulo>/*`.** Visão geral e Sistema não se desligam; página de um módulo não pode depender de rota/link de outro módulo desligável.
- No front, um módulo **não importa de `modulos/<outro>/`**. Se um tipo precisa atravessar, ele sobe para `compartilhado/`. Página que chama endpoint de outro módulo é exceção e leva comentário dizendo por quê (hoje: `Canais` → recalcular estimados, `Inventário` → sincronizar saldo).
- Sem MediatR/CQRS/camadas extras: serviço por feature, endpoint fino, validação com `ArgumentException` → 400.
- Mensagens ao usuário em português. Commits pequenos e em português.
- Mudou o modelo? Gere a migration; o CI falha se houver mudança pendente.
