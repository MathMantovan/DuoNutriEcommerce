# Deploy e go-live (1 VPS com Docker Compose)

## 1. Servidor
Docker + Compose, portas 80/443 abertas, DNS de `STORE_HOST` e `ADMIN_HOST` apontando para o IP.

```bash
git clone <repo> && cd DuoNutriEcommerce
cp .env.example .env     # preencha tudo (ver abaixo)
docker compose up -d --build
docker compose run --rm prerender   # SEO da loja (rode de novo quando o catálogo mudar)
```

## 2. `.env` obrigatório
| Variável | Como obter |
|---|---|
| `POSTGRES_PASSWORD` | senha forte nova (não reutilize a do exemplo) |
| `Admin__PasswordHash` | `dotnet run --project src/DuoNutri.Api -- hash-password "senha"`. **Obrigatório em produção**: `Admin__Password` (texto puro) só vale em Development e é ignorada no servidor; sem o hash o login responde 503 |
| `Security__TokenKey` | `openssl rand -base64 32` |
| `STORE_HOST`, `ADMIN_HOST`, `ACME_EMAIL` | domínios e e-mail do Let's Encrypt |
| `BLING_CLIENT_ID/SECRET/REDIRECT_URI` | app no Bling (Central de Extensões). Redirect: `https://<ADMIN_HOST>/api/auth/bling/callback` |
| `FRONTEND_URL` | `https://<ADMIN_HOST>` |
| `Admin__Modulos__Loja/Estoque/Vendas/Financeiro` | `true`/`false` (padrão `true`). Esconde o módulo no painel: **MVP só com o Financeiro = os outros três em `false`**. Muda com `docker compose up -d` (a API relê o `.env`), sem rebuild do painel. Só esconde menu e rotas; a API não é bloqueada |
| `MercadoPago__*` | painel do Mercado Pago. **Comece com credenciais de teste** |

**Sessão do painel.** As chaves que assinam o cookie de login ficam no volume `dpkeys` (`DataProtection__Pasta=/data/keys`, já no compose). Por isso um `docker compose up -d` não desloga a administradora. Só na primeira vez com este volume todo mundo sai uma vez. Apagar o volume (`docker volume rm`) tem o mesmo efeito. As chaves ficam sem cifra no disco, como o `.env`: quem lê o volume do servidor já alcança os segredos.

## 3. Conectar o Bling (somente leitura primeiro)
1. Entre no admin → Configurações → **Conectar ao Bling**.
2. Rode "Sincronizar tudo". Confira: pedidos, canais, saldos e os **ids de situação cancelada** (`Bling:SituacaoCanceladaIds`, padrão `[12]`).
3. Configure `BLING_DEPOSITO_ID` e `BLING_LOJA_PROPRIO_ID`.
4. Cadastre os webhooks no Bling (opcional, só acelera o sync): `https://<STORE_HOST ou ADMIN_HOST>/api/webhooks/bling` — a assinatura usa o client secret.

## 4. Liberar escrita no Bling (por etapas)
1. `BLING_READ_ONLY=false` **e** `BLING_SKUS_PILOTO=SKU1,SKU2` (2–3 SKUs sem importância).
2. No admin, crie um SKU de teste e faça uma entrada de estoque: confira no Bling (cadastro e saldo).
3. Faça uma compra de teste na loja: o pedido deve aparecer no Bling com baixa de estoque.
4. Valide o campo `operacao` de `POST /estoques` (`B` = balanço absoluto?) e o formato de `POST /pedidos/vendas` na conta real.
5. Esvazie `BLING_SKUS_PILOTO` para liberar todos.

## 5. Mercado Pago
1. Configure o webhook (evento *Pagamentos*) para `https://<STORE_HOST>/api/webhooks/mercadopago` e copie o segredo para `MercadoPago__WebhookSecret`.
2. Teste Pix e cartão com credenciais de teste; só depois troque pelas de produção.
3. O formulário de cartão usa o Mercado Pago Bricks e **exige `MercadoPago__PublicKey`**; sem ela só o Pix aparece.

## 6. Checklist antes de publicar
- [ ] Trocar placeholders `[ ]` no site (frete grátis, parcelas, CNPJ, endereço — `web/store/src/components/Layout.tsx`).
- [ ] Fotos e textos próprios (as de `legacy/assets` são provisórias e algumas são de outras marcas).
- [ ] Política de privacidade e termos (LGPD: coletamos nome, e-mail, CPF, endereço).
- [ ] Rotacionar senhas que já tenham usado os valores antigos do `.env.example`.
- [ ] Copiar `./backups` para fora do servidor (o dump diário fica no mesmo disco).
- [ ] Newsletter da home é só visual (não envia nada).
- [ ] Frete é valor fixo (`Frete__Valor`); cálculo por CEP/transportadora fica para depois.

## 7. Operação
- Alertas aparecem no topo do admin (`/alertas`): envios ao Bling com erro, pedidos pagos sem Bling, saldo velho/negativo.
- Pedidos da loja: admin → **Pedidos da loja** (reenvio ao Bling com um clique).
- Hangfire: `https://<ADMIN_HOST>/hangfire` (login do admin).
- Restaurar backup: `gunzip -c backups/duonutri-AAAAMMDD-HHMMSS.sql.gz | docker compose exec -T postgres psql -U duonutri duonutri`.
