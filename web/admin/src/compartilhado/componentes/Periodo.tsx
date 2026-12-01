import { useState } from 'react'
import { hojeISO, somarDias } from '@/compartilhado/lib/format'
import { cx, Entrada } from './ui'

export interface Intervalo {
  de: string
  ate: string
  preset: 'hoje' | '7d' | '30d' | 'custom'
}

export const intervaloPreset = (p: 'hoje' | '7d' | '30d'): Intervalo => {
  const ate = hojeISO()
  const dias = p === 'hoje' ? 0 : p === '7d' ? 6 : 29
  return { de: somarDias(ate, -dias), ate, preset: p }
}

export function useIntervalo(inicial: 'hoje' | '7d' | '30d' = '30d') {
  return useState<Intervalo>(() => intervaloPreset(inicial))
}

const OPCOES: { id: 'hoje' | '7d' | '30d'; rotulo: string }[] = [
  { id: 'hoje', rotulo: 'Hoje' },
  { id: '7d', rotulo: '7 dias' },
  { id: '30d', rotulo: '30 dias' },
]

export function SeletorPeriodo({ valor, onChange }: { valor: Intervalo; onChange: (i: Intervalo) => void }) {
  return (
    <div className="flex flex-wrap items-center gap-2">
      <div className="inline-flex rounded-lg border border-borda bg-white p-0.5">
        {OPCOES.map((o) => (
          <button
            key={o.id}
            type="button"
            onClick={() => onChange(intervaloPreset(o.id))}
            className={cx('rounded-md px-3 py-1.5 text-sm font-medium transition', valor.preset === o.id ? 'bg-marca-600 text-white' : 'text-suave hover:text-tinta')}
          >
            {o.rotulo}
          </button>
        ))}
        <button
          type="button"
          onClick={() => onChange({ ...valor, preset: 'custom' })}
          className={cx('rounded-md px-3 py-1.5 text-sm font-medium transition', valor.preset === 'custom' ? 'bg-marca-600 text-white' : 'text-suave hover:text-tinta')}
        >
          Personalizado
        </button>
      </div>
      {valor.preset === 'custom' && (
        <div className="flex items-center gap-1.5">
          <Entrada type="date" value={valor.de} max={valor.ate} onChange={(e) => e.target.value && onChange({ ...valor, de: e.target.value })} aria-label="Data inicial" />
          <span className="text-suave">até</span>
          <Entrada type="date" value={valor.ate} min={valor.de} onChange={(e) => e.target.value && onChange({ ...valor, ate: e.target.value })} aria-label="Data final" />
        </div>
      )}
    </div>
  )
}
