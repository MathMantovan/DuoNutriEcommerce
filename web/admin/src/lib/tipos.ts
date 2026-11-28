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
export interface EstoqueLinha {
  produtoId: number
  sku: string
  nome: string
  saldo: number
  estoqueMinimo: number
  mediaDiaria30d: number
  diasCobertura: number | null
  abaixoDoMinimo: boolean
  precoCusto: number | null
  saldoAtualizadoEm: string | null
}
export interface ProdutoBusca {
  id: number
  sku: string
  nome: string
  saldo: number
}
export interface Pagina<T> {
  total: number
  paginaAtual: number
  tamanhoPagina: number
  itens: T[]
}
export interface PedidoLista {
  id: number
  numero: string | null
  numeroLoja: string | null
  canal: string
  data: string
  situacao: string
  receita: number
  total: number
  origem: string
  cliente: string | null
}
export interface MovimentacaoLista {
  id: number
  produtoId: number
  sku: string
  produto: string
  tipo: 'Entrada' | 'Saida' | 'Ajuste'
  quantidade: number
  custoUnitario: number | null
  observacao: string | null
  criadoEm: string
  criadoPor: string
  status: 'Pendente' | 'Ok' | 'Erro'
  erro: string | null
}
export interface Canal {
  id: number
  nome: string
  tipo: string
  importavel: boolean
  taxas: { comissaoPct: number; taxaFixa: number; impostoPct: number; taxaFixaPorItem: boolean } | null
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
export interface Config {
  bling: { conectado: boolean; expiraEm: string | null; readOnly: boolean }
  sincronizacoes: { recurso: string; ultimaExecucaoOk: string | null; ultimoResumo: string | null }[]
}
export interface Embalagem {
  id: number
  data: string
  canalId: number | null
  valor: number
  observacao: string | null
}

export type SkuAdmin = {
  id: number; produtoId: number; codigo: string; rotulo: string; preco: number; precoDe: number | null
  estoqueSeguranca: number; ordem: number; ativo: boolean; saldo: number
  statusBling: 'Ok' | 'Pendente' | 'Erro'; blingErro: string | null; blingId: number | null
}
export type ImagemAdmin = { id: number; url: string; alt: string; ordem: number }
export type ProdutoAdmin = {
  id: number; slug: string; nome: string; descricao: string; marca: string; categoria: string
  seoTitulo: string | null; seoDescricao: string | null; publicado: boolean; skus: SkuAdmin[]; imagens: ImagemAdmin[]
}
