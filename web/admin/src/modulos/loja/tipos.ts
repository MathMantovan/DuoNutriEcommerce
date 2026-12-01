export type SkuAdmin = {
  id: number; produtoId: number; codigo: string; rotulo: string; preco: number; precoDe: number | null
  estoqueSeguranca: number; ordem: number; ativo: boolean; saldo: number
  statusBling: 'Ok' | 'Pendente' | 'Erro'; blingErro: string | null; blingId: number | null
}
export type ImagemAdmin = { id: number; url: string; alt: string; ordem: number }

/** Linha do inventário vista pela vitrine. `vitrineNome` diz em qual produto ele já está publicado. */
export type ProdutoInventario = {
  produtoId: number
  sku: string
  nome: string
  saldo: number
  precoCusto: number | null
  jaNaVitrine: boolean
  vitrineNome: string | null
}
export type ProdutoAdmin = {
  id: number; slug: string; nome: string; descricao: string; marca: string; categoria: string
  seoTitulo: string | null; seoDescricao: string | null; publicado: boolean; skus: SkuAdmin[]; imagens: ImagemAdmin[]
}
