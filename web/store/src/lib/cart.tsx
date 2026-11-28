import { createContext, useContext, useEffect, useMemo, useReducer, type ReactNode } from 'react'

export type ItemCarrinho = { skuId: number; codigo: string; slug: string; nome: string; rotulo: string; preco: number; qtd: number; imagem: string | null; max: number }
type Acao =
  | { t: 'add'; item: Omit<ItemCarrinho, 'qtd'>; qtd: number }
  | { t: 'qtd'; skuId: number; qtd: number }
  | { t: 'remover'; skuId: number }
  | { t: 'limpar' }

const CHAVE = 'duonutri.carrinho.v1'

/** Reducer puro (testavel): quantidade sempre entre 1 e o disponivel conhecido. */
export function reducer(itens: ItemCarrinho[], a: Acao): ItemCarrinho[] {
  switch (a.t) {
    case 'add': {
      const ex = itens.find((i) => i.skuId === a.item.skuId)
      if (ex) return itens.map((i) => (i === ex ? { ...i, max: a.item.max, preco: a.item.preco, qtd: Math.min(i.qtd + a.qtd, Math.max(a.item.max, 1)) } : i))
      return [...itens, { ...a.item, qtd: Math.min(a.qtd, Math.max(a.item.max, 1)) }]
    }
    case 'qtd': return itens.map((i) => (i.skuId === a.skuId ? { ...i, qtd: Math.max(1, Math.min(a.qtd, Math.max(i.max, 1))) } : i))
    case 'remover': return itens.filter((i) => i.skuId !== a.skuId)
    case 'limpar': return []
  }
}

export const totalItens = (itens: ItemCarrinho[]) => itens.reduce((s, i) => s + i.qtd, 0)
export const subtotal = (itens: ItemCarrinho[]) => Math.round(itens.reduce((s, i) => s + i.preco * i.qtd, 0) * 100) / 100

function carregar(): ItemCarrinho[] {
  try { const j = JSON.parse(localStorage.getItem(CHAVE) ?? '[]'); return Array.isArray(j) ? j : [] } catch { return [] }
}

type Ctx = { itens: ItemCarrinho[]; add: (i: Omit<ItemCarrinho, 'qtd'>, q?: number) => void; setQtd: (id: number, q: number) => void; remover: (id: number) => void; limpar: () => void }
const C = createContext<Ctx | null>(null)

export function CarrinhoProvider({ children }: { children: ReactNode }) {
  const [itens, dispatch] = useReducer(reducer, [], carregar)
  useEffect(() => { try { localStorage.setItem(CHAVE, JSON.stringify(itens)) } catch { /* modo privado */ } }, [itens])
  const v = useMemo<Ctx>(() => ({
    itens,
    add: (item, qtd = 1) => dispatch({ t: 'add', item, qtd }),
    setQtd: (skuId, qtd) => dispatch({ t: 'qtd', skuId, qtd }),
    remover: (skuId) => dispatch({ t: 'remover', skuId }),
    limpar: () => dispatch({ t: 'limpar' }),
  }), [itens])
  return <C.Provider value={v}>{children}</C.Provider>
}

export function useCarrinho() {
  const c = useContext(C)
  if (!c) throw new Error('CarrinhoProvider ausente')
  return c
}
