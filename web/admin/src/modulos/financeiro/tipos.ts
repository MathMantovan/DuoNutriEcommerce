export interface MargemLinha {
  chave: string
  id: number | null
  receita: number
  taxas: number
  custo: number
  margem: number
  margemPct: number | null
  incompleta: boolean
  origem: string
}
export interface Categoria {
  id: number
  nome: string
  tipo: 'Entrada' | 'Saida'
}
export interface CategoriaTotal {
  categoriaId: number
  categoria: string
  tipo: 'Entrada' | 'Saida'
  total: number
  pctDoTotal: number
}
export interface ResumoFinanceiro {
  de: string
  ate: string
  receitas: number
  despesas: number
  saldo: number
  margemPct: number | null
  ticketMedio: number
  pendenteReceber: number
  pendentePagar: number
  categorias: CategoriaTotal[]
}
export interface MesFluxo {
  mes: number
  entradas: number
  saidas: number
  resultado: number
  margemPct: number | null
  operacoes: number
}
export interface Lancamento {
  id: number
  data: string
  categoriaId: number
  categoria: string
  tipo: 'Entrada' | 'Saida'
  descricao: string
  contraparte: string | null
  valor: number
  status: 'Pago' | 'Pendente' | 'Cancelado'
  observacao: string | null
  origem: string
  pedidoId: number | null
}
export interface PreviaImportacao {
  canal: string
  arquivo: string
  hash: string
  jaImportado: boolean
  linhasLidas: number
  casadas: number
  semCorrespondencia: number
  totalTaxas: number
  totalLiquido: number
  naoCasadas: { linha: number; idPedido: string }[]
}
export interface ImportacaoLista {
  id: number
  canal: string
  arquivo: string
  linhasLidas: number
  linhasOk: number
  linhasErro: number
  criadoEm: string
  criadoPor: string
}
/** Custo de embalagem do dia, rateado entre os pedidos do dia na margem. */
export interface Embalagem {
  id: number
  data: string
  canalId: number | null
  valor: number
  observacao: string | null
}
