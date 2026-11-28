import { useEffect, useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { Seo } from '../components/Seo'
import { moeda } from '../lib/api'
import { status, type StatusPedido } from '../lib/checkout'

const TEXTO: Record<StatusPedido['status'], string> = {
  AguardandoPagamento: 'Aguardando pagamento', Pago: 'Pagamento confirmado', Cancelado: 'Pedido cancelado', Expirado: 'Prazo de pagamento encerrado', Reembolsado: 'Pagamento devolvido',
}

export default function Pedido() {
  const { numero = '' } = useParams()
  const [q] = useSearchParams()
  const token = q.get('token') ?? ''
  const [s, setS] = useState<StatusPedido | null>(null)
  const [erro, setErro] = useState(false)
  const [copiado, setCopiado] = useState(false)

  useEffect(() => {
    let vivo = true
    let t: ReturnType<typeof setTimeout>
    const tick = async () => {
      try {
        const r = await status(numero, token)
        if (!vivo) return
        setS(r); setErro(false)
        if (r.status === 'AguardandoPagamento') t = setTimeout(tick, 4000)      // acompanha ate pagar
      } catch { if (vivo) { setErro(true); t = setTimeout(tick, 8000) } }
    }
    tick()
    return () => { vivo = false; clearTimeout(t) }
  }, [numero, token])

  const copiar = async () => { if (s?.pix) { await navigator.clipboard.writeText(s.pix.copiaECola); setCopiado(true); setTimeout(() => setCopiado(false), 2000) } }

  if (!s) return <div className="wrap sec"><p>{erro ? 'Não encontramos este pedido. Confira o link recebido.' : 'Carregando pedido…'}</p></div>
  return (
    <div className="wrap sec">
      <Seo titulo={`Pedido ${s.numero} — DUO NUTRI`} />
      <h1>Pedido {s.numero}</h1>
      <p className={s.status === 'Pago' ? 'ok' : s.status === 'AguardandoPagamento' ? '' : 'erro'} role="status">{TEXTO[s.status]} · {moeda(s.total)}{s.motivo ? ` — ${s.motivo}` : ''}</p>
      {s.status === 'AguardandoPagamento' && s.pix && (
        <div className="pix">
          <h2>Pague com Pix</h2>
          {s.pix.qrCodeBase64 && <img src={`data:image/png;base64,${s.pix.qrCodeBase64}`} alt="QR Code do Pix" width={220} height={220} />}
          <p>Copie o código e cole no app do seu banco (Pix copia e cola):</p>
          <textarea readOnly value={s.pix.copiaECola} aria-label="Código Pix copia e cola" />
          <button className="btn" onClick={copiar}>{copiado ? 'Copiado ✓' : 'Copiar código'}</button>
          {s.pix.expiraEm && <p className="mono">Válido até {new Date(s.pix.expiraEm).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })}</p>}
          <p>Esta página atualiza sozinha quando o pagamento for confirmado.</p>
        </div>
      )}
      {s.status === 'Pago' && <p>Obrigado pela compra! Enviamos a confirmação por e-mail e a nota fiscal será emitida em breve.</p>}
      {s.status !== 'AguardandoPagamento' && s.status !== 'Pago' && <Link to="/" className="btn">Voltar à loja</Link>}
    </div>
  )
}
