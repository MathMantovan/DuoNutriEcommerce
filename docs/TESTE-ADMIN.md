# Roteiro de teste do admin

Passada módulo a módulo no painel, com banco local limpo e **dados reais do Bling**. Marque `[x]` no que passou,
deixe `[ ]` no que falhou e escreva o que viu na linha de baixo. Os itens são numerados para você poder apontar
("item 3.5 quebrou") sem precisar descrever de novo.

Cenário assumido: `BLING_READ_ONLY=true` (padrão), gateway de pagamento fake (Development), sem seed de dados.

---

## Antes de apontar um bug

Boa parte do que parece errado aqui é decisão de projeto. Confira esta lista antes de anotar — se o
comportamento está abaixo, ele está certo.

- **Saldo nunca muda por ação no admin.** O Bling é o único escritor de estoque. Movimentação daqui é um
  *comando*; o número só muda depois que o sync traz o saldo de volta. Ver `CLAUDE.md`, regra 1.
- **Com `BLING_READ_ONLY=true` nada sai daqui.** Movimentação fica `Pendente`, pedido da loja fica `Pendente`,
  SKU criado pelo "Cadastrar novo" fica sem vínculo. Tudo isso é a trava funcionando, não falha.
- **Caixa ≠ DRE.** Caixa é regime de caixa (lançamento, data do pagamento); DRE é competência (data do pedido,
  CMV pelo custo gravado no item). Os dois não batem de propósito e não devem ser somados. Regra 7.
- **Pedido cancelado aparece na lista e fica fora dos totais.** Regra 9.
- **Margem "estimada" não é erro.** Enquanto o relatório do canal não for importado, a margem usa as taxas de
  Vendas › Canais e se marca como estimada. Vira "real" depois da importação.
- **Disponível na loja é menor que o saldo do inventário.** Loja mostra `saldo Bling − estoque de segurança −
  reservas`. Diferença é esperada. Regra 2.
- **Reserva de compra paga não expira.** Só reserva `Ativa` expira; a `Confirmada` conta para sempre. Como em
  modo somente leitura o pedido nunca chega ao Bling, **cada compra de teste reduz o disponível da vitrine em
  definitivo**. Ver "Limpando entre testes" no fim.
- **O alerta "Pedidos da loja pagos que ainda não chegaram ao Bling" vai disparar.** Ele aparece 15 min depois de
  qualquer compra de teste em modo somente leitura. Esperado.
- **Produto sem custo deixa a margem incompleta** e é sinalizado como tal.
- **O custo não se edita aqui.** `Produto.PrecoCusto` é espelho de `precos.precoCustoMedio` (ou `precoCusto`) do
  Bling, igual ao saldo. "Sem custo no Bling" quer dizer preencher lá, não aqui. Regra 10.

### O que não dá para testar agora

Precisa de `BLING_READ_ONLY=false` (e o Bling **não tem sandbox** — escreve na conta real, então use
`BLING_SKUS_PILOTO` com um SKU só):

- criação de SKU no Bling pelo "Cadastrar novo";
- envio de movimentação de estoque;
- pedido da loja chegando ao Bling e baixando estoque lá;
- alerta de "movimentações pendentes há mais de 30 min" (só existe fora do modo somente leitura).

---

## 0. Preparação

- [ ] **0.1** `.env` com `BLING_CLIENT_ID`, `BLING_CLIENT_SECRET`, `BLING_REDIRECT_URI` e `Security__TokenKey`.
- [ ] **0.2** `aspire run` sobe Postgres, API (:8080), admin (:5173) e loja (:5174) sem erro.
- [ ] **0.3** Login no admin com o usuário de `Admin__Username`.
- [ ] **0.4** Banco limpo: Catálogo, Pedidos, Caixa e Inventário abrem vazios, sem tela de erro.

---

## 1. Sistema

Primeiro módulo a testar: todo o resto depende do Bling conectado.

- [ ] **1.1** Sistema › Bling mostra **Não conectado** e o banner de aviso aparece no topo das outras páginas.
- [ ] **1.2** "Conectar ao Bling" leva ao OAuth e volta para `/sistema/bling?bling=ok` com aviso verde.
- [ ] **1.3** Badge muda para **Conectado** e mostra "Token válido até …".
- [ ] **1.4** Badge **Somente leitura** presente, e o card "Modo de escrita" explica como liberar.
- [ ] **1.5** O banner de "Bling não conectado" some de todas as páginas depois de conectar.
- [ ] **1.6** Sistema › Sincronização: antes do primeiro sync, os quatro recursos dizem "Nunca sincronizado".
- [ ] **1.7** "Sincronizar tudo agora" enfileira e, em instantes, os quatro mostram data e resumo.
- [ ] **1.8** Sincronizar cada recurso individualmente funciona (canais, produtos, pedidos, saldos).
- [ ] **1.9** O resumo de cada recurso bate com a realidade (nº de canais, de produtos, de pedidos).
- [ ] **1.10** Erro de conexão (ex.: revogar o app no Bling) mostra mensagem legível, não tela branca.

Anotações:

---

## 2. Início (visão geral)

- [ ] **2.1** Período sem pedidos: KPIs zerados, sem quebrar e sem `NaN`.
- [ ] **2.2** Depois do sync: faturamento, pedidos, ticket médio, itens e margem aparecem.
- [ ] **2.3** Seletor Hoje / 7 dias / 30 dias / Personalizado recalcula tudo na tela.
- [ ] **2.4** "Faturamento por canal ao longo do tempo" bate com "Resumo por canal" no mesmo período.
- [ ] **2.5** Top 10 produtos ordena por receita e por quantidade.
- [ ] **2.6** "vs. período anterior" faz sentido (e some quando não há base de comparação).
- [ ] **2.7** Os números batem com o Bling para um período que você consiga conferir à mão.

Anotações:

---

## 3. Estoque

### Inventário

- [ ] **3.1** Lista os produtos sincronizados com o saldo vindo do Bling.
- [ ] **3.2** Coluna "Atualizado" mostra quando aquele saldo chegou.
- [ ] **3.3** Busca encontra por código do SKU e por nome.
- [ ] **3.4** "Somente abaixo do mínimo" filtra corretamente.
- [ ] **3.5** Clicar no **mínimo** abre edição inline; Enter salva, Esc cancela, sair do campo salva.
- [ ] **3.6** O **custo** aparece só para leitura (não abre edição ao clicar); sem custo no Bling mostra "sem custo".
- [ ] **3.7** Os contadores "N abaixo do mínimo" e "N sem custo no Bling" batem com a lista.
- [ ] **3.7b** Preencher o preço de custo de um produto no Bling e sincronizar faz o valor aparecer aqui.
- [ ] **3.7c** Produto com custo zerado no Bling continua como "sem custo" (não aparece R$ 0,00).
- [ ] **3.8** Cobertura em dias e média/dia (30d) fazem sentido para um produto que você conheça.
- [ ] **3.9** "Atualizar saldos" muda a coluna "Atualizado" (o saldo só muda se mudou no Bling).

### Movimentações

- [ ] **3.10** Aviso de modo somente leitura visível no topo.
- [ ] **3.11** Nova movimentação de **Entrada** com produto, quantidade e custo salva com a mensagem
  "Movimentação salva. Modo somente leitura: ela NÃO foi enviada ao Bling."
- [ ] **3.12** Ela aparece no histórico como **Pendente**.
- [ ] **3.13** O saldo no Inventário **não muda** (é o comportamento certo).
- [ ] **3.14** Com "gerar lançamento" marcado, aparece um lançamento correspondente no Caixa.
- [ ] **3.15** A entrada avisa que a compra vira saída no Financeiro e que o custo do produto não muda por aqui;
  o custo no Inventário realmente **não** muda depois de salvar.
- [ ] **3.16** Botão "Reenviar" não aparece em modo somente leitura.
- [ ] **3.17** Movimentação de **Ajuste** e de **Saída** também salvam.
- [ ] **3.18** Validação: quantidade zero ou negativa é recusada com mensagem em português.

Anotações:

---

## 4. Loja

### Catálogo

- [ ] **4.1** Lista vazia mostra "Nenhum produto cadastrado".
- [ ] **4.2** "Novo produto": nome, categoria, marca, descrição e SEO salvam.
- [ ] **4.3** Slug em branco é gerado a partir do nome; acento e símbolo saem.
- [ ] **4.4** Dois produtos com o mesmo nome não colidem no slug.
- [ ] **4.5** Em Variantes, a aba **Do inventário** vem selecionada por padrão.
- [ ] **4.6** A busca do inventário encontra por SKU e por nome, e mostra o saldo à direita.
- [ ] **4.7** Escolher um item mostra a barra verde de confirmação com "Trocar", e só quatro campos.
- [ ] **4.8** "Adicionar à vitrine" cria a variante, que passa a listar código, preço e saldo Bling.
- [ ] **4.9** O mesmo item volta na busca **desabilitado**, com "já na vitrine em …".
- [ ] **4.10** Variante vinda do inventário mostra **Bling: Ok** (não "Pendente").
- [ ] **4.11** "Variante" em branco herda o nome do produto.
- [ ] **4.12** Preço zero e preço "de" menor que o preço são recusados.
- [ ] **4.13** Aba "Cadastrar novo" com um SKU que já existe mostra a mensagem mandando usar o inventário.
- [ ] **4.14** Desativar e reativar uma variante funciona.
- [ ] **4.15** Imagens: upload de arquivo e colar URL; remover funciona.
- [ ] **4.16** Marcar "Publicado na loja" faz o produto aparecer em :5174; desmarcar tira.
- [ ] **4.17** Na loja, o disponível é `saldo − segurança − reservas`, menor que o saldo do inventário.

### Pedidos da loja

- [ ] **4.18** Lista vazia antes de qualquer compra.
- [ ] **4.19** Compra de teste na loja (Pix fake) + `POST /store/dev/aprovar/{numero}` marca o pedido como pago.
- [ ] **4.20** O pedido aparece aqui com **BlingStatus Pendente** e o motivo "Modo somente leitura…".
- [ ] **4.21** O mesmo pedido aparece em Vendas › Pedidos e no Caixa.
- [ ] **4.22** O disponível daquele SKU na loja cai (reserva confirmada).

Anotações:

---

## 5. Vendas

### Pedidos

- [ ] **5.1** Lista os pedidos que vieram do Bling, de todos os canais.
- [ ] **5.2** Filtro por canal funciona.
- [ ] **5.3** Filtro por situação funciona.
- [ ] **5.4** Seletor de período funciona.
- [ ] **5.5** Paginação funciona e o total bate.
- [ ] **5.6** Pedido cancelado aparece na lista, mas não entra nos totais do Início.

### Vendas diretas

- [ ] **5.7** Nova venda com o seletor de produto, quantidade e preço salva.
- [ ] **5.8** Ela vira pedido no canal "Venda Direta" e aparece em Vendas › Pedidos.
- [ ] **5.9** Entra no faturamento do Início e no Caixa.
- [ ] **5.10** Cancelar a venda direta tira ela dos totais.
- [ ] **5.11** A movimentação de estoque gerada fica **Pendente** (modo somente leitura).

### Canais

- [ ] **5.12** Lista só marketplaces (não mostra Loja própria nem Venda Direta).
- [ ] **5.13** Editar comissão, taxa fixa e imposto e salvar; recarregar mantém o valor.
- [ ] **5.14** "fixa por item" é salvo junto.
- [ ] **5.15** Comissão acima de 100 ou taxa negativa são recusadas com mensagem.
- [ ] **5.16** "Recalcular pedidos estimados" devolve a contagem de pedidos atualizados.
- [ ] **5.17** Depois do recálculo, a margem daqueles pedidos reflete a taxa nova.

Anotações:

---

## 6. Financeiro

### Caixa

- [ ] **6.1** Resumo do período: receitas, despesas, saldo, pendente a receber e a pagar.
- [ ] **6.2** Novo lançamento manual de entrada e de saída.
- [ ] **6.3** Editar e excluir um lançamento **manual**.
- [ ] **6.4** Lançamento **automático** (vindo de pedido ou movimentação) não oferece editar nem excluir.
- [ ] **6.5** Filtro por tipo e por categoria.
- [ ] **6.6** Totais por categoria batem com a lista.
- [ ] **6.7** "Exportar xlsx" baixa um arquivo que abre.

### Margem

- [ ] **6.8** Agrupamento por canal, por produto e por pedido.
- [ ] **6.8a** Em "Por pedido", a coluna **Pedido** mostra o nome do item (com `+N` quando há mais de um e o
  nome completo no tooltip), não o id. Pedido sem item gravado cai no número, em cinza. A tela termina em `%`
  (sem as colunas Taxas e Custo), sem rolagem horizontal em tela larga.
- [ ] **6.8b** Em "Por pedido", todos os pedidos do mesmo dia mostram o **mesmo** valor na coluna Embalagem
  (o custo do dia dividido pelo número de pedidos daquele dia).
- [ ] **6.8c** Em "Por produto", um produto vendido em N pedidos acumula N cotas de embalagem — é soma, não
  rateio desigual.
- [ ] **6.9** Origem aparece como real, estimado ou misto, conforme o caso.
- [ ] **6.10** Produto sem custo marca a linha como incompleta.
- [ ] **6.11** A conta fecha: receita − taxas − custo = margem.

### DRE

- [ ] **6.12** Mesmo período: receita bruta, CMV, lucro bruto, despesas operacionais e resultado.
- [ ] **6.13** O resultado difere do saldo do Caixa — e isso é esperado (competência x caixa).
- [ ] **6.14** Compra de mercadoria não aparece duas vezes (via CMV e via despesa).

### Embalagem

Embalagem agora é estoque: a compra entra pelo Caixa e vira saldo, e só o que é **usado** no dia vira custo
dos pedidos daquele dia. Comprar R$ 800 não joga mais R$ 800 na margem de um dia só.

- [ ] **6.15** Lançar no Caixa uma saída na categoria **Embalagens e Papelaria** (ex.: R$ 800).
- [ ] **6.16** Em Embalagem › Registrar compra, essa saída aparece na lista para escolher.
- [ ] **6.17** Repartir em tipos (Caixa G 10×R$ 40, Sacola PP 10×R$ 20, Caixa M 10×R$ 20) soma R$ 800 e salva.
- [ ] **6.18** O grid de estoque mostra os três tipos com quantidade, valor unitário e valor total.
- [ ] **6.19** A mesma saída some da lista de compras pendentes (não dá para repartir duas vezes).
- [ ] **6.19b** No Caixa, essa saída passa a mostrar o selo **em embalagem** no lugar de Editar/Excluir, e
  tentar alterá-la ou excluí-la é recusado com mensagem (não com erro de banco).
- [ ] **6.19c** O aviso em Registrar compra deixa claro, **antes** de salvar, que o lançamento ficará travado.
- [ ] **6.20** Repartir além do valor do lançamento é recusado, e a tela mostra quanto passou.
- [ ] **6.21** "Lançar uso de embalagem" abre o modal com a data de hoje e um campo por tipo.
- [ ] **6.21b** O modal tem, à esquerda, o grid "Pedidos de DD/MM/AAAA" com cliente, canal e itens (qtd ×
  nome) e a contagem de pedidos; trocar o dia do uso troca o grid. Dia sem pedido mostra "Nenhum pedido neste dia".
- [ ] **6.21c** O grid não traz pedido cancelado, e o conjunto é o mesmo que recebe a cota na Margem do dia.
- [ ] **6.22** Pedir mais do que há em estoque mostra o aviso e bloqueia o botão.
- [ ] **6.23** O modal mostra o custo do dia somando quantidade × valor unitário enquanto você digita.
- [ ] **6.24** Salvar o uso baixa o estoque no grid e cria a linha em "Usos lançados".
- [ ] **6.25** "Desfazer" devolve as unidades ao estoque e tira a linha.
- [ ] **6.26** A margem dos pedidos daquele dia passa a incluir o custo do uso, rateado entre eles.
- [ ] **6.27** No DRE, a linha Embalagem é o custo do uso, e a compra de R$ 800 **não** aparece nas despesas
  operacionais (senão o mesmo dinheiro contaria duas vezes).
- [ ] **6.28** Comprar o mesmo tipo mais caro depois muda o valor unitário para o custo médio, mas **não** muda
  o custo de um uso já lançado.

### Importações

- [ ] **6.29** Canal não importável aparece como "(em breve)" e desabilita o upload.
- [ ] **6.30** Importar relatório do Mercado Livre mostra a prévia: linhas lidas, casadas, sem correspondência.
- [ ] **6.31** Confirmar grava e o histórico registra quem e quando.
- [ ] **6.32** Importar o mesmo arquivo de novo é detectado como já importado.
- [ ] **6.33** Depois da importação, a margem daqueles pedidos passa de "estimado" para "real".
- [ ] **6.34** Arquivo inválido ou de outro canal dá erro claro, sem gravar nada.

Anotações:

---

## 7. Transversais

- [ ] **7.1** Menu com Visão geral no topo, os quatro módulos (Loja, Estoque, Vendas, Financeiro) em sanfona
  **fechados por padrão**, e Sistema separado no rodapé, sempre visível.
- [ ] **7.1b** Clicar no nome do módulo abre/fecha a lista (seta gira); abrir um não fecha os outros.
- [ ] **7.1c** Abrir direto um endereço de módulo (ex.: `/financeiro/margem`) já vem com aquele módulo aberto e
  o item destacado; módulo fechado que contém a página atual mantém o cabeçalho destacado.
- [ ] **7.1d** Com o módulo fechado, Tab não entra nos links dele; aberto, entra.
- [ ] **7.1e** Módulos desligados por env somem do menu e o endereço volta para o início. Teste com
  `Admin__Modulos__Loja=false`, `Estoque`, `Vendas` (MVP só com Financeiro), reiniciando a API: `/loja/catalogo`
  e o antigo `/catalogo` caem em `/`; `/margem` ainda vai para `/financeiro/margem`; Visão geral e Sistema
  continuam. Lembre: isso esconde a tela, não bloqueia a API.
- [ ] **7.2** O item da página atual fica destacado.
- [ ] **7.3** Rotas antigas redirecionam: `/configuracoes` → `/sistema/bling`, `/catalogo` → `/loja/catalogo`,
  `/pedidos` → `/vendas/pedidos`, `/dre` → `/financeiro/dre`, `/margem`, `/importacoes`, `/movimentacoes`,
  `/vendas-diretas`, `/pedidos-loja`.
- [ ] **7.4** Raiz de módulo cai no primeiro item: `/loja`, `/estoque`, `/vendas`, `/financeiro`, `/sistema`.
- [ ] **7.5** URL inexistente volta para o Início.
- [ ] **7.6** Em página longa (Início, Pedidos), a barra lateral fica fixa e o rodapé com Sistema e Sair
  continua acessível sem rolar a página toda.
- [ ] **7.7** Em 375 px: menu abre e fecha, conteúdo empilha, nada corta.
- [ ] **7.8** Tab percorre o menu com foco visível.
- [ ] **7.9** Sair volta para o login; sessão expirada também.
- [ ] **7.9b** Login com senha errada mostra "Usuário ou senha inválidos" (sem detalhe de qual errou); depois de 5
  tentativas em 1 minuto o servidor passa a recusar (429).
- [ ] **7.9c** Em **produção** (`ASPNETCORE_ENVIRONMENT=Production`): só com `Admin__Password` e sem
  `Admin__PasswordHash`, o login responde 503 e o log avisa que a senha em texto é ignorada. Com o hash, entra.
- [ ] **7.9d** `docker compose up -d` (recriando o container da API) **não** desloga a administradora, desde que
  o volume `dpkeys` exista. Na primeira subida com o volume novo todo mundo sai uma vez.
- [ ] **7.10** Erro de API aparece como mensagem em português, nunca tela branca.
- [ ] **7.11** Todos os textos em português, sem termo técnico vazando para o usuário.

Anotações:

---

## Limpando entre testes

Compra de teste deixa reserva `Confirmada`, que não expira e continua descontando do disponível da vitrine
enquanto o pedido não chegar ao Bling — o que nunca acontece em modo somente leitura. Não existe botão de
cancelar pedido da loja no admin, então a limpeza hoje é no banco:

```sql
-- libera as reservas de um pedido da loja especifico
UPDATE reservas_estoque SET "Status" = 2 WHERE "PedidoLojaId" = <id>;
```

`Status = 2` é `Liberada`. Para zerar tudo, o caminho mais limpo é derrubar o volume do Postgres do Aspire e
subir de novo, refazendo o sync.

> Se esse atrito atrapalhar muito, dá para incluir no admin um "cancelar pedido da loja" que libera as reservas —
> é útil em produção também, para pedido que não vai ser atendido.
