# DuoNutri — E-commerce + Admin

Loja virtual da DuoNutri com painel de gestão, integrada ao **Bling** (que já distribui para Mercado Livre, Shopee, Amazon e TikTok).

| Parte | Tecnologia | Pasta |
|---|---|---|
| API + jobs | .NET 10, EF Core, PostgreSQL, Hangfire | `src/` |
| Loja (cliente) | React + Vite (SEO por prerender) | `web/store` |
| Admin (equipe) | React 19 + Vite + Tailwind | `web/admin` |
| Protótipo original | HTML/CSS/JS puro | `legacy/` |

**Princípio central:** o Bling é a fonte da verdade de SKU, estoque, pedidos e NF-e. Aqui ficam a vitrine, o checkout
(Mercado Pago: Pix e cartão) e o financeiro (caixa, margem e DRE).

## Rodar em desenvolvimento

### Com Aspire (recomendado)
Requisitos: .NET 10, Node, Docker ou Podman em execução e o CLI do Aspire (`dotnet tool install -g Aspire.Cli`).
```bash
aspire run
```
Sobe tudo em ordem, cada etapa esperando a anterior ficar saudável: **Postgres → API (`/health`) → admin → loja**.
O painel do Aspire (link no terminal) mostra estado, logs e URLs.

| Recurso | URL |
|---|---|
| API | http://localhost:8080 (Hangfire em `/hangfire`) |
| Admin | http://localhost:5173 — login `admin` / `admin` |
| Loja | http://localhost:5174 |

O AppHost ([src/DuoNutri.AppHost](src/DuoNutri.AppHost/AppHost.cs)) cria o Postgres 16 num volume (`duonutri-aspire-pgdata`),
injeta a connection string, liga `SEED_FAKE_DATA`/`SEED_VITRINE` e roda `npm ci` nos fronts. O `.env` continua valendo
para o resto (Bling, Mercado Pago etc.). Senha do admin: `dotnet user-secrets set "Parameters:admin-password" "nova" --project src/DuoNutri.AppHost`.

### Manual
```bash
cp .env.example .env      # SEED_FAKE_DATA=true e SEED_VITRINE=true para dados de exemplo
# Postgres (Docker): docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=troque duonutri-pg ... ou use o compose
dotnet run --project src/DuoNutri.Api         # http://localhost:8080
cd web/admin && npm ci && npm run dev         # http://localhost:5173  (login: Admin__Username / Admin__Password)
cd web/store && npm ci && npm run dev         # http://localhost:5174
```
Em Development o pagamento é simulado: após gerar um Pix, `POST /store/dev/aprovar/{numero}` aprova o pedido.

## Testes
```bash
dotnet test DuoNutri.sln
TEST_PG_CONNECTION="Host=localhost;Username=postgres;Password=...;Database=dntest" dotnet test DuoNutri.sln   # inclui Postgres real e a corrida de estoque
cd web/store && npx vitest run
```

## Documentação
- `PLAN.md` — arquitetura, decisões e status de cada fase.
- `CLAUDE.md` — regras do código que não podem quebrar.
- `docs/DEPLOY.md` — go-live, Bling, Mercado Pago e checklist.
- `docs/dash-PLAN.md` — plano original do DuoNutriDash (de onde veio o admin/financeiro).
