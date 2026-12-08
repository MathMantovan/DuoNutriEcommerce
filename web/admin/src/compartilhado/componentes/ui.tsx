import type { ButtonHTMLAttributes, InputHTMLAttributes, ReactNode, SelectHTMLAttributes } from 'react'
import { percentual } from '@/compartilhado/lib/format'

export const cx = (...c: (string | false | null | undefined)[]) => c.filter(Boolean).join(' ')

export function Card({ titulo, acao, children, className }: { titulo?: string; acao?: ReactNode; children: ReactNode; className?: string }) {
  return (
    <section className={cx('rounded-xl border border-borda bg-white', className)}>
      {(titulo || acao) && (
        <header className="flex items-center justify-between gap-3 border-b border-borda px-4 py-3">
          <h2 className="text-sm font-semibold">{titulo}</h2>
          {acao}
        </header>
      )}
      <div className="p-4">{children}</div>
    </section>
  )
}

export function Titulo({ children, sub, acao }: { children: ReactNode; sub?: ReactNode; acao?: ReactNode }) {
  return (
    <div className="mb-5 flex flex-wrap items-end justify-between gap-3">
      <div>
        <h1 className="text-xl font-semibold tracking-tight">{children}</h1>
        {sub && <p className="mt-0.5 text-sm text-suave">{sub}</p>}
      </div>
      {acao}
    </div>
  )
}

export function Kpi({ rotulo, valor, variacao, nota }: { rotulo: string; valor: string; variacao?: number | null; nota?: string }) {
  return (
    <div className="rounded-xl border border-borda bg-white p-4">
      <p className="text-xs font-medium uppercase tracking-wide text-suave">{rotulo}</p>
      <p className="num mt-1.5 text-2xl font-semibold tracking-tight">{valor}</p>
      <div className="mt-1 min-h-9 text-xs">
        {variacao !== undefined &&
          (variacao === null ? (
            <p className="text-suave">sem base de comparação</p>
          ) : (
            <p className={cx('num font-medium', variacao >= 0 ? 'text-marca-600' : 'text-red-600')}>
              {variacao >= 0 ? '▲' : '▼'} {percentual(Math.abs(variacao))} <span className="font-normal text-suave">vs. período anterior</span>
            </p>
          ))}
        {nota && <p className="text-suave">{nota}</p>}
      </div>
    </div>
  )
}

const CORES_BADGE = {
  verde: 'bg-marca-50 text-marca-700 ring-marca-100',
  vermelho: 'bg-red-50 text-red-700 ring-red-100',
  amarelo: 'bg-amber-50 text-amber-800 ring-amber-100',
  cinza: 'bg-slate-100 text-slate-700 ring-slate-200',
  azul: 'bg-sky-50 text-sky-700 ring-sky-100',
}
export function Badge({ cor = 'cinza', children, title }: { cor?: keyof typeof CORES_BADGE; children: ReactNode; title?: string }) {
  return (
    <span title={title} className={cx('inline-flex items-center rounded-full px-2 py-0.5 text-xs font-medium ring-1 ring-inset', CORES_BADGE[cor])}>
      {children}
    </span>
  )
}

export function Botao({ variante = 'primario', className, ...p }: ButtonHTMLAttributes<HTMLButtonElement> & { variante?: 'primario' | 'neutro' | 'perigo' }) {
  const base = 'inline-flex items-center justify-center gap-1.5 rounded-lg px-3.5 py-2 text-sm font-medium transition disabled:cursor-not-allowed disabled:opacity-50'
  const v = {
    primario: 'bg-marca-600 text-white hover:bg-marca-700',
    neutro: 'border border-borda bg-white text-tinta hover:bg-slate-50',
    perigo: 'border border-red-200 bg-white text-red-700 hover:bg-red-50',
  }[variante]
  return <button type="button" {...p} className={cx(base, v, className)} />
}

const campo = 'w-full rounded-lg border border-borda bg-white px-3 py-2 text-sm outline-none transition focus:border-marca-500 focus:ring-2 focus:ring-marca-100'

export function Campo({ rotulo, children, dica }: { rotulo: string; children: ReactNode; dica?: string }) {
  return (
    <label className="block">
      <span className="mb-1 block text-xs font-medium text-suave">{rotulo}</span>
      {children}
      {dica && <span className="mt-1 block text-xs text-suave">{dica}</span>}
    </label>
  )
}
export const Entrada = (p: InputHTMLAttributes<HTMLInputElement>) => <input {...p} className={cx(campo, p.className)} />
export const Selecao = (p: SelectHTMLAttributes<HTMLSelectElement>) => <select {...p} className={cx(campo, p.className)} />

export function Aviso({ tipo = 'info', children }: { tipo?: 'info' | 'alerta' | 'erro' | 'ok'; children: ReactNode }) {
  const c = {
    info: 'border-sky-200 bg-sky-50 text-sky-900',
    alerta: 'border-amber-200 bg-amber-50 text-amber-900',
    erro: 'border-red-200 bg-red-50 text-red-900',
    ok: 'border-marca-100 bg-marca-50 text-marca-700',
  }[tipo]
  return <div className={cx('rounded-lg border px-3.5 py-2.5 text-sm', c)}>{children}</div>
}

export function Carregando({ texto = 'Carregando…' }: { texto?: string }) {
  return <p className="py-10 text-center text-sm text-suave">{texto}</p>
}

export function Vazio({ children }: { children: ReactNode }) {
  return <p className="py-10 text-center text-sm text-suave">{children}</p>
}

export function ErroQuery({ erro }: { erro: unknown }) {
  return <Aviso tipo="erro">{erro instanceof Error ? erro.message : 'Falha ao carregar os dados.'}</Aviso>
}

export function Modal({ aberto, titulo, onFechar, children, largo = false }: { aberto: boolean; titulo: string; onFechar: () => void; children: ReactNode; largo?: boolean }) {
  if (!aberto) return null
  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/40 p-4" onMouseDown={onFechar}>
      <div role="dialog" aria-modal="true" aria-label={titulo} className={cx('max-h-[90vh] w-full overflow-auto rounded-xl bg-white shadow-xl', largo ? 'max-w-4xl' : 'max-w-lg')} onMouseDown={(e) => e.stopPropagation()}>
        <header className="flex items-center justify-between border-b border-borda px-5 py-3.5">
          <h3 className="text-base font-semibold">{titulo}</h3>
          <button type="button" onClick={onFechar} aria-label="Fechar" className="rounded p-1 text-suave hover:bg-slate-100">✕</button>
        </header>
        <div className="p-5">{children}</div>
      </div>
    </div>
  )
}
