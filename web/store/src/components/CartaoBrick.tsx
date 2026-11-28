import { useEffect, useRef, useState } from 'react'
import type { PagamentoCartao } from '../lib/checkout'

/* eslint-disable @typescript-eslint/no-explicit-any */
declare global { interface Window { MercadoPago?: any } }

function carregarSdk(): Promise<void> {
  if (window.MercadoPago) return Promise.resolve()
  return new Promise((ok, falha) => {
    const s = document.createElement('script')
    s.src = 'https://sdk.mercadopago.com/js/v2'
    s.onload = () => ok()
    s.onerror = () => falha(new Error('Nao foi possivel carregar o Mercado Pago.'))
    document.head.appendChild(s)
  })
}

/** Cartao via Mercado Pago Bricks (o numero do cartao nunca passa pelo nosso servidor). Requer chave publica. */
export function CartaoBrick({ publicKey, valor, email, aoPagar }: { publicKey: string; valor: number; email: string; aoPagar: (c: PagamentoCartao) => Promise<void> }) {
  const alvo = useRef<HTMLDivElement>(null)
  const [erro, setErro] = useState<string | null>(null)

  useEffect(() => {
    let controller: { unmount: () => void } | undefined
    let vivo = true
    carregarSdk().then(async () => {
      if (!vivo || !alvo.current) return
      const mp = new window.MercadoPago(publicKey, { locale: 'pt-BR' })
      controller = await mp.bricks().create('cardPayment', alvo.current.id, {
        initialization: { amount: valor, payer: { email } },
        callbacks: {
          onReady: () => {},
          onError: (e: { message?: string }) => setErro(e?.message ?? 'Erro no formulario do cartao.'),
          onSubmit: async (d: { token: string; installments: number; payment_method_id: string; issuer_id?: string }) => {
            await aoPagar({ token: d.token, parcelas: d.installments, metodoId: d.payment_method_id, emissorId: d.issuer_id ?? null })
          },
        },
      })
    }).catch((e) => setErro(e.message))
    return () => { vivo = false; controller?.unmount() }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [publicKey, valor, email])

  return <>{erro && <p className="erro" role="alert">{erro}</p>}<div id="brick-cartao" ref={alvo} /></>
}
