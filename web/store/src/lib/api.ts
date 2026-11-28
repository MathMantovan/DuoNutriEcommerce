export type Variante = { skuId: number; codigo: string; rotulo: string; preco: number; precoDe: number | null; disponivel: number }
export type ProdutoResumo = { slug: string; nome: string; marca: string; categoria: string; precoMinimo: number; precoDeMinimo: number | null; imagem: string | null; disponivel: boolean }
export type Produto = {
  slug: string; nome: string; descricao: string; marca: string; categoria: string; seoTitulo: string | null; seoDescricao: string | null
  imagens: { url: string; alt: string }[]; variantes: Variante[]
}

export class ApiError extends Error {
  status: number
  detalhes?: unknown
  constructor(status: number, message: string, detalhes?: unknown) { super(message); this.status = status; this.detalhes = detalhes }
}

async function req<T>(method: string, path: string, body?: unknown): Promise<T> {
  const res = await fetch(`/api${path}`, { method, headers: body ? { 'Content-Type': 'application/json' } : undefined, body: body ? JSON.stringify(body) : undefined })
  if (!res.ok) {
    let j: { erro?: string } | undefined
    try { j = await res.json() } catch { /* sem corpo */ }
    throw new ApiError(res.status, j?.erro ?? `Erro ${res.status}`, j)
  }
  return (res.headers.get('content-type')?.includes('json') ? await res.json() : undefined) as T
}

export const api = {
  produtos: (categoria?: string) => req<ProdutoResumo[]>('GET', `/store/produtos${categoria ? `?categoria=${encodeURIComponent(categoria)}` : ''}`),
  produto: (slug: string) => req<Produto>('GET', `/store/produtos/${encodeURIComponent(slug)}`),
  post: <T>(path: string, body: unknown) => req<T>('POST', path, body),
  get: <T>(path: string) => req<T>('GET', path),
}

/** Imagens enviadas pelo admin ficam em /media na API (acessiveis em /api/media). */
export const urlImagem = (u: string | null | undefined) => (!u ? null : u.startsWith('/media') ? `/api${u}` : u)
export const moeda = (v: number) => v.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' })
export const CATEGORIAS = [
  { id: 'proteina', nome: 'Proteínas' }, { id: 'creatina', nome: 'Creatina' }, { id: 'pre', nome: 'Pré-treino' },
  { id: 'vitamina', nome: 'Vitaminas' }, { id: 'kit', nome: 'Kits' },
]
