/** Pedido de qualquer canal, inclusive a loja propria. Cancelado fica na lista e fora dos totais. */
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
