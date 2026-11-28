import { useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { CartaoBrick } from '../components/CartaoBrick'
import { Seo } from '../components/Seo'
import { ApiError, moeda } from '../lib/api'
import { subtotal, useCarrinho } from '../lib/cart'
import { config, cotar, cpfValido, finalizar, soDigitos, type Dados, type PagamentoCartao } from '../lib/checkout'
import { useFetch } from '../lib/useFetch'

const vazio: Dados = { nome: '', email: '', documento: '', telefone: '', cep: '', logradouro: '', numero: '', complemento: '', bairro: '', cidade: '', uf: '' }

export default function Checkout() {
  const { itens, limpar } = useCarrinho()
  const nav = useNavigate()
  const [d, setD] = useState<Dados>(vazio)
  const [metodo, setMetodo] = useState<'pix' | 'cartao'>('pix')
  const [erro, setErro] = useState<string | null>(null)
  const [enviando, setEnviando] = useState(false)
  const cfg = useFetch(config, [])
  const cot = useFetch(() => (itens.length ? cotar(itens) : Promise.resolve(null)), [JSON.stringify(itens.map((i) => [i.skuId, i.qtd]))])
  const set = (k: keyof Dados) => (e: { target: { value: string } }) => setD({ ...d, [k]: e.target.value })

  if (itens.length === 0) return <div className="wrap sec"><h1>Checkout</h1><p>Sua sacola está vazia. <Link to="/">Voltar à loja</Link></p></div>

  const total = cot.dados?.total ?? subtotal(itens)
  const validar = (): string | null => {
    if (d.nome.trim().length < 3) return 'Informe o nome completo.'
    if (!/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(d.email)) return 'E-mail inválido.'
    if (!cpfValido(d.documento)) return 'CPF inválido.'
    if (soDigitos(d.cep).length !== 8) return 'CEP inválido.'
    if (!d.logradouro || !d.numero || !d.bairro || !d.cidade) return 'Preencha o endereço completo.'
    if (d.uf.trim().length !== 2) return 'UF inválida (2 letras).'
    return null
  }

  const enviar = async (cartao?: PagamentoCartao) => {
    setErro(null)
    const v = validar()
    if (v) { setErro(v); throw new Error(v) }
    setEnviando(true)
    try {
      const r = await finalizar(itens, d, metodo, cartao)
      if (r.status === 'Cancelado') { setErro(r.mensagem ?? 'Pagamento não aprovado.'); return }
      limpar()
      nav(`/pedido/${r.numero}?token=${r.token}`)
    } catch (e) {
      setErro(e instanceof ApiError ? e.message : 'Não foi possível concluir o pedido. Tente novamente.')
      throw e
    } finally { setEnviando(false) }
  }

  const submit = (e: FormEvent) => { e.preventDefault(); if (metodo === 'pix') enviar().catch(() => {}) }

  return (
    <div className="wrap sec">
      <Seo titulo="Checkout — DUO NUTRI" />
      <h1>Finalizar compra</h1>
      <form className="form" onSubmit={submit} noValidate>
        <h2>Seus dados</h2>
        <label>Nome completo<input value={d.nome} onChange={set('nome')} autoComplete="name" required /></label>
        <div className="linha">
          <label>E-mail<input type="email" value={d.email} onChange={set('email')} autoComplete="email" required /></label>
          <label>CPF<input inputMode="numeric" value={d.documento} onChange={set('documento')} required /></label>
        </div>
        <label>Telefone (opcional)<input inputMode="tel" value={d.telefone} onChange={set('telefone')} autoComplete="tel" /></label>
        <h2>Entrega</h2>
        <div className="linha">
          <label>CEP<input inputMode="numeric" value={d.cep} onChange={set('cep')} autoComplete="postal-code" required /></label>
          <label>Número<input value={d.numero} onChange={set('numero')} required /></label>
        </div>
        <label>Endereço<input value={d.logradouro} onChange={set('logradouro')} autoComplete="address-line1" required /></label>
        <div className="linha">
          <label>Complemento<input value={d.complemento} onChange={set('complemento')} /></label>
          <label>Bairro<input value={d.bairro} onChange={set('bairro')} required /></label>
        </div>
        <div className="linha">
          <label>Cidade<input value={d.cidade} onChange={set('cidade')} required /></label>
          <label>UF<input maxLength={2} value={d.uf} onChange={(e) => setD({ ...d, uf: e.target.value.toUpperCase() })} required /></label>
        </div>

        <h2>Pagamento</h2>
        <div className="filtros" role="radiogroup" aria-label="Meio de pagamento">
          <button type="button" role="radio" aria-checked={metodo === 'pix'} className={`filtro${metodo === 'pix' ? ' ativo' : ''}`} onClick={() => setMetodo('pix')}>Pix</button>
          {cfg.dados?.cartaoHabilitado && <button type="button" role="radio" aria-checked={metodo === 'cartao'} className={`filtro${metodo === 'cartao' ? ' ativo' : ''}`} onClick={() => setMetodo('cartao')}>Cartão de crédito</button>}
        </div>

        <div className="resumo"><span>Subtotal</span><span>{moeda(subtotal(itens))}</span></div>
        <div className="resumo"><span>Frete</span><span>{cot.dados ? (cot.dados.frete === 0 ? 'Grátis' : moeda(cot.dados.frete)) : '…'}</span></div>
        <div className="resumo"><b>Total</b><b>{moeda(total)}</b></div>

        {erro && <p className="erro" role="alert">{erro}</p>}
        {metodo === 'pix'
          ? <button className="btn" disabled={enviando}>{enviando ? 'Gerando Pix…' : 'Pagar com Pix'}</button>
          : cfg.dados && <CartaoBrick publicKey={cfg.dados.mercadoPagoPublicKey} valor={total} email={d.email} aoPagar={(c) => enviar(c)} />}
      </form>
    </div>
  )
}
