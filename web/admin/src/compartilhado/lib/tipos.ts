// Tipos que mais de um modulo usa. O que pertence a um modulo so fica em modulos/<modulo>/tipos.ts:
// se um tipo precisar atravessar a fronteira, ele sobe para ca em vez de virar import cruzado.

export interface Pagina<T> {
  total: number
  paginaAtual: number
  tamanhoPagina: number
  itens: T[]
}

/** Canal de venda. Nasce em Vendas, mas Financeiro rateia custo e importa relatorio por canal. */
export interface Canal {
  id: number
  nome: string
  tipo: string
  importavel: boolean
  taxas: { comissaoPct: number; taxaFixa: number; impostoPct: number; taxaFixaPorItem: boolean } | null
}

/** Busca de produto por SKU/nome: usada por Estoque e por Vendas, servida pelo shell. */
export interface ProdutoBusca {
  id: number
  sku: string
  nome: string
  saldo: number
}

/** Estado que o shell mostra no banner e o modulo Sistema detalha. */
export interface Config {
  bling: { conectado: boolean; expiraEm: string | null; readOnly: boolean }
  sincronizacoes: { recurso: string; ultimaExecucaoOk: string | null; ultimoResumo: string | null }[]
}
