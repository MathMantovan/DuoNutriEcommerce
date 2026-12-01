/** Linha do inventario. `saldo` vem do Bling; `estoqueMinimo` e `precoCusto` sao cadastrados aqui. */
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

/** Movimentacao e um comando enviado ao Bling, nao uma baixa local. `status` e o do envio. */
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
