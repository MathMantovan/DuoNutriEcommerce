// Tipos da visao geral. Ela e a unica tela que cruza modulos, por isso vive na raiz do painel.

export interface ResumoCanal {
  canalId: number | null
  canal: string
  faturamento: number
  pedidos: number
  ticketMedio: number
  itens: number
  margem: number
}
export interface ResumoPeriodo {
  faturamento: number
  pedidos: number
  ticketMedio: number
  itens: number
  margem: number
  margemPct: number | null
  margemIncompleta: boolean
  origemTaxas: 'real' | 'estimado' | 'misto'
  porCanal: ResumoCanal[]
}
export interface Resumo {
  de: string
  ate: string
  atual: ResumoPeriodo
  anterior: ResumoPeriodo
}
export interface PontoSerie {
  periodo: string
  canal: string
  faturamento: number
  pedidos: number
}
export interface TopProduto {
  produtoId: number | null
  sku: string
  nome: string
  quantidade: number
  receita: number
}
