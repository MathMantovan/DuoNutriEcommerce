// Fonte unica da estrutura do painel: o menu e as rotas saem daqui, para nao divergirem.
//
// Um modulo e um trabalho recorrente, com objetos proprios e cadencia propria. Nao e a origem do dado:
// quase tudo nasce no Bling, entao agrupar por origem nao delimita nada. Por isso o estoque tem modulo
// proprio (trabalho diario, objetos proprios, lido pela Loja e pelo Financeiro) e a integracao com o Bling
// nao e um modulo de negocio: e a sala de maquinas, no rodape do menu.

export type ItemNav = { to: string; rotulo: string }
export type GrupoNav = { id: string; rotulo: string; itens: ItemNav[]; rodape?: boolean }

/** Modulos que podem ser desligados. Sistema (rodape) e a visao geral ficam sempre. */
export type ModuloId = 'loja' | 'estoque' | 'vendas' | 'financeiro'
export type ModulosAtivos = Record<ModuloId, boolean>

/**
 * Valor de reserva quando a API nao manda `modulos` (API mais antiga que o painel): mostra tudo, como antes.
 * Quem decide de verdade e a API, por `Admin__Modulos__<Nome>` (ver docs/DEPLOY.md).
 */
export const MODULOS_PADRAO: ModulosAtivos = { loja: true, estoque: true, vendas: true, financeiro: true }

/** Grupo visivel no menu: o do rodape (Sistema) sempre; os demais se o modulo estiver ligado. */
export const grupoAtivo = (g: GrupoNav, ativos: ModulosAtivos) => !!g.rodape || ativos[g.id as ModuloId] === true

/** Modulo de um caminho do painel (`/financeiro/margem` -> `financeiro`); undefined na raiz e fora dos modulos. */
export const moduloDoCaminho = (caminho: string): ModuloId | undefined => {
  const id = caminho.split('/')[1]
  return id && id in MODULOS_PADRAO ? (id as ModuloId) : undefined
}

/** A visao geral cruza modulos, por isso fica na raiz e fora dos grupos. */
export const INICIO: ItemNav = { to: '/', rotulo: 'Visão geral' }

export const MODULOS: GrupoNav[] = [
  {
    id: 'loja',
    rotulo: 'Loja',
    itens: [
      { to: '/loja/catalogo', rotulo: 'Catálogo' },
      { to: '/loja/pedidos', rotulo: 'Pedidos da loja' },
    ],
  },
  {
    id: 'estoque',
    rotulo: 'Estoque',
    itens: [
      { to: '/estoque/inventario', rotulo: 'Inventário' },
      { to: '/estoque/movimentacoes', rotulo: 'Movimentações' },
    ],
  },
  {
    id: 'vendas',
    rotulo: 'Vendas',
    itens: [
      { to: '/vendas/pedidos', rotulo: 'Pedidos' },
      { to: '/vendas/diretas', rotulo: 'Vendas diretas' },
      { to: '/vendas/canais', rotulo: 'Canais' },
    ],
  },
  {
    id: 'financeiro',
    rotulo: 'Financeiro',
    itens: [
      { to: '/financeiro/caixa', rotulo: 'Caixa' },
      { to: '/financeiro/margem', rotulo: 'Margem' },
      { to: '/financeiro/dre', rotulo: 'DRE' },
      { to: '/financeiro/importacoes', rotulo: 'Importações' },
      { to: '/financeiro/embalagem', rotulo: 'Embalagem' },
    ],
  },
  {
    id: 'sistema',
    rotulo: 'Sistema',
    rodape: true,
    itens: [
      { to: '/sistema/bling', rotulo: 'Bling' },
      { to: '/sistema/sincronizacao', rotulo: 'Sincronização' },
    ],
  },
]

/**
 * Endereco plano antigo (de antes dos modulos) para o novo, para favorito e link colado nao morrerem.
 * A raiz de cada modulo (`/estoque`, `/financeiro`, ...) nao entra aqui: ela cai no primeiro item do
 * grupo pela rota index, em App.tsx.
 */
export const REDIRECIONAMENTOS: Record<string, string> = {
  '/catalogo': '/loja/catalogo',
  '/pedidos-loja': '/loja/pedidos',
  '/movimentacoes': '/estoque/movimentacoes',
  '/pedidos': '/vendas/pedidos',
  '/vendas-diretas': '/vendas/diretas',
  '/dre': '/financeiro/dre',
  '/margem': '/financeiro/margem',
  '/importacoes': '/financeiro/importacoes',
  '/configuracoes': '/sistema/bling',
}
