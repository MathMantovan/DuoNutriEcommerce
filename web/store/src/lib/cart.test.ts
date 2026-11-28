import { describe, expect, it } from 'vitest'
import { reducer, subtotal, totalItens, type ItemCarrinho } from './cart'

const base = { skuId: 1, codigo: 'DN-001', slug: 'whey', nome: 'Whey', rotulo: '900 g', preco: 100, imagem: null, max: 3 }
const item = (q: number): ItemCarrinho => ({ ...base, qtd: q })

describe('carrinho', () => {
  it('soma ao adicionar o mesmo SKU e respeita o estoque disponivel', () => {
    let s = reducer([], { t: 'add', item: base, qtd: 2 })
    s = reducer(s, { t: 'add', item: base, qtd: 5 })
    expect(s).toHaveLength(1)
    expect(s[0].qtd).toBe(3)
  })
  it('quantidade fica entre 1 e o maximo', () => {
    expect(reducer([item(2)], { t: 'qtd', skuId: 1, qtd: 0 })[0].qtd).toBe(1)
    expect(reducer([item(2)], { t: 'qtd', skuId: 1, qtd: 99 })[0].qtd).toBe(3)
  })
  it('remove, limpa e totaliza', () => {
    const itens = [item(2), { ...item(1), skuId: 2, preco: 49.9 }]
    expect(totalItens(itens)).toBe(3)
    expect(subtotal(itens)).toBe(249.9)
    expect(reducer(itens, { t: 'remover', skuId: 1 })).toHaveLength(1)
    expect(reducer(itens, { t: 'limpar' })).toEqual([])
  })
  it('permite 1 unidade mesmo sem disponibilidade conhecida (validacao final e no servidor)', () => {
    expect(reducer([], { t: 'add', item: { ...base, max: 0 }, qtd: 1 })[0].qtd).toBe(1)
  })
})
