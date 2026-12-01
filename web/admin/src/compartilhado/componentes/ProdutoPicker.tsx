import { useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { api } from '@/compartilhado/lib/api'
import { numero } from '@/compartilhado/lib/format'
import type { ProdutoBusca } from '@/compartilhado/lib/tipos'
import { Entrada } from './ui'

/** Busca de produto por SKU/nome com debounce. */
export function ProdutoPicker({ valor, onChange }: { valor: ProdutoBusca | null; onChange: (p: ProdutoBusca | null) => void }) {
  const [texto, setTexto] = useState('')
  const [termo, setTermo] = useState('')
  const [aberto, setAberto] = useState(false)

  useEffect(() => {
    const t = setTimeout(() => setTermo(texto), 250)
    return () => clearTimeout(t)
  }, [texto])

  const res = useQuery({ queryKey: ['produtos-busca', termo], queryFn: () => api.get<ProdutoBusca[]>('/produtos/busca', { q: termo }), enabled: aberto })

  if (valor)
    return (
      <div className="flex items-center justify-between gap-2 rounded-lg border border-borda bg-slate-50 px-3 py-2 text-sm">
        <span className="truncate"><strong>{valor.sku}</strong> · {valor.nome} <span className="text-suave">(saldo {numero(valor.saldo)})</span></span>
        <button type="button" className="text-suave hover:text-tinta" onClick={() => { onChange(null); setTexto('') }} aria-label="Trocar produto">✕</button>
      </div>
    )

  return (
    <div className="relative">
      <Entrada placeholder="Digite SKU ou nome do produto…" value={texto} onFocus={() => setAberto(true)} onChange={(e) => { setTexto(e.target.value); setAberto(true) }} onBlur={() => setTimeout(() => setAberto(false), 150)} />
      {aberto && (
        <ul className="absolute z-20 mt-1 max-h-64 w-full overflow-auto rounded-lg border border-borda bg-white py-1 shadow-lg" role="listbox">
          {res.isPending && <li className="px-3 py-2 text-sm text-suave">Buscando…</li>}
          {res.data?.length === 0 && <li className="px-3 py-2 text-sm text-suave">Nenhum produto encontrado.</li>}
          {res.data?.map((p) => (
            <li key={p.id}>
              <button type="button" role="option" aria-selected={false} className="block w-full px-3 py-2 text-left text-sm hover:bg-marca-50" onMouseDown={() => { onChange(p); setAberto(false) }}>
                <strong>{p.sku}</strong> · {p.nome} <span className="text-suave">(saldo {numero(p.saldo)})</span>
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
