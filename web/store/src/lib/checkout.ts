import { api } from './api'
import type { ItemCarrinho } from './cart'

export type PixInfo = { copiaECola: string; qrCodeBase64: string | null; expiraEm: string | null }
export type Cotacao = { subtotal: number; frete: number; total: number }
export type Resultado = { numero: string; token: string; status: string; subtotal: number; frete: number; total: number; pix: PixInfo | null; mensagem: string | null }
export type StatusPedido = { numero: string; status: 'AguardandoPagamento' | 'Pago' | 'Cancelado' | 'Expirado' | 'Reembolsado'; motivo: string | null; total: number; pix: PixInfo | null; processando: boolean }
export type Config = { mercadoPagoPublicKey: string; cartaoHabilitado: boolean; gatewayFake: boolean }

export type Dados = {
  nome: string; email: string; documento: string; telefone: string
  cep: string; logradouro: string; numero: string; complemento: string; bairro: string; cidade: string; uf: string
}
export type PagamentoCartao = { token: string; parcelas: number; metodoId: string; emissorId: string | null }

export const soDigitos = (s: string) => s.replace(/\D/g, '')

/** Mesma regra do servidor (modulo 11); o servidor revalida. */
export function cpfValido(cpf: string): boolean {
  const d = soDigitos(cpf)
  if (d.length !== 11 || /^(\d)\1+$/.test(d)) return false
  for (let t = 9; t < 11; t++) {
    let soma = 0
    for (let i = 0; i < t; i++) soma += Number(d[i]) * (t + 1 - i)
    if (((soma * 10) % 11) % 10 !== Number(d[t])) return false
  }
  return true
}

export const cotar = (itens: ItemCarrinho[]) => api.post<Cotacao>('/store/frete', { itens: itens.map((i) => ({ skuId: i.skuId, qtd: i.qtd })) })
export const config = () => api.get<Config>('/store/config')
export const status = (numero: string, token: string) => api.get<StatusPedido>(`/store/pedidos/${encodeURIComponent(numero)}?token=${encodeURIComponent(token)}`)

export function finalizar(itens: ItemCarrinho[], d: Dados, metodo: 'pix' | 'cartao', cartao?: PagamentoCartao) {
  return api.post<Resultado>('/store/checkout', {
    itens: itens.map((i) => ({ skuId: i.skuId, qtd: i.qtd })),
    cliente: { nome: d.nome, email: d.email, documento: soDigitos(d.documento), telefone: soDigitos(d.telefone) || null },
    endereco: { cep: soDigitos(d.cep), logradouro: d.logradouro, numero: d.numero, complemento: d.complemento || null, bairro: d.bairro, cidade: d.cidade, uf: d.uf },
    pagamento: { metodo, token: cartao?.token ?? null, parcelas: cartao?.parcelas ?? 1, metodoId: cartao?.metodoId ?? null, emissorId: cartao?.emissorId ?? null },
  })
}
