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
  /** Já virou estoque de embalagem: não se altera nem se exclui. */
  emEmbalagem: boolean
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
// --- Embalagem ---
// A compra entra pelo caixa e vira estoque; so o que e usado no dia vira custo dos pedidos daquele dia.

/** Linha do estoque de embalagem. */
export interface EmbalagemItemLinha {
  id: number
  nome: string
  quantidade: number
  valorUnitario: number
  valorTotal: number
}
export interface EmbalagemEstoque {
  itens: EmbalagemItemLinha[]
  valorTotal: number
}

/** Saida de embalagem no caixa ainda nao repartida em itens. */
export interface LancamentoDisponivel {
  id: number
  data: string
  descricao: string
  valor: number
}

export interface UsoItemLinha {
  itemId: number
  nome: string
  quantidade: number
  valorUnitario: number
  total: number
}
export interface UsoLinha {
  id: number
  data: string
  total: number
  criadoPor: string
  observacao: string | null
  itens: UsoItemLinha[]
}

/** Uma linha por pedido na Margem. `taxas` vem sem a embalagem, que tem coluna propria. */
export interface PedidoMargemLinha {
  pedidoId: number
  numero: string | null
  dia: string
  canal: string
  receita: number
  taxas: number
  embalagem: number
  custo: number
  margem: number
  margemPct: number | null
  incompleta: boolean
  origem: string
  /** Nome de cada item do pedido; aparece no lugar do id na coluna Pedido. */
  itens: string[]
}

/** Pedido de um dia, mostrado no modal de uso de embalagem. */
export interface PedidoDoDia {
  id: number
  numero: string | null
  canal: string
  cliente: string | null
  itens: { nome: string; quantidade: number }[]
}
