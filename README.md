# DuoNutri — E-commerce + Admin

Monorepo em consolidação (ver plano de arquitetura aprovado).

- `legacy/` — protótipo visual HTML/CSS/JS puro (base da futura loja em Vite + React). Rodar: `cd legacy && python3 -m http.server 8000`.
- `src/`, `tests/` — backend vindo do **DuoNutriDash** (.NET 9 + EF Core + Postgres + Hangfire + cliente Bling v3). *Migração para .NET 10 e renomeação `DuoNutri.*` → `DuoNutri.*` pendente (Fase 0).*
- `web/` — front do admin (React 19 + Vite) vindo do Dash.
- `docs/dash-PLAN.md` — plano original do Dash.

## Arquitetura (resumo)
Bling = fonte da verdade de SKU/estoque/pedidos/NF-e; este sistema = vitrine, checkout (Mercado Pago) e financeiro/margem.
Backend único .NET + 1 PostgreSQL; duas webs (loja e admin).

## Próximos passos (Fase 0)
1. Instalar SDK .NET 10; trocar `net9.0` → `net10.0` e `global.json`; renomear namespaces.
2. Adicionar o front ao `docker-compose.yml`, CI e `CLAUDE.md`.
3. Rotacionar quaisquer senhas que já tenham usado os valores antigos do `.env.example`.
