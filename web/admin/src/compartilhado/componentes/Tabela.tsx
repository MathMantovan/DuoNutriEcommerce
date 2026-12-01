import {
  flexRender,
  getCoreRowModel,
  getFilteredRowModel,
  getSortedRowModel,
  useReactTable,
  type ColumnDef,
  type SortingState,
} from '@tanstack/react-table'
import { useState } from 'react'
import { cx, Vazio } from './ui'

interface Props<T> {
  dados: T[]
  colunas: ColumnDef<T, any>[] // eslint-disable-line @typescript-eslint/no-explicit-any
  filtro?: string
  vazio?: string
  destaque?: (linha: T) => boolean
  tamanhoInicial?: SortingState
}

/** Tabela ordenável (clique no cabeçalho) com filtro global opcional. */
export function Tabela<T>({ dados, colunas, filtro, vazio = 'Nada para mostrar.', destaque, tamanhoInicial = [] }: Props<T>) {
  const [sorting, setSorting] = useState<SortingState>(tamanhoInicial)
  const t = useReactTable({
    data: dados,
    columns: colunas,
    state: { sorting, globalFilter: filtro },
    onSortingChange: setSorting,
    getCoreRowModel: getCoreRowModel(),
    getSortedRowModel: getSortedRowModel(),
    getFilteredRowModel: getFilteredRowModel(),
  })
  const linhas = t.getRowModel().rows
  if (linhas.length === 0) return <Vazio>{vazio}</Vazio>

  return (
    <div className="overflow-x-auto">
      <table className="w-full min-w-max text-sm">
        <thead>
          {t.getHeaderGroups().map((g) => (
            <tr key={g.id} className="border-b border-borda text-left text-xs font-medium uppercase tracking-wide text-suave">
              {g.headers.map((h) => {
                const ord = h.column.getIsSorted()
                const num = (h.column.columnDef.meta as { num?: boolean } | undefined)?.num
                return (
                  <th key={h.id} className={cx('px-3 py-2.5', num && 'text-right')}>
                    {h.column.getCanSort() ? (
                      <button type="button" onClick={h.column.getToggleSortingHandler()} className="inline-flex items-center gap-1 uppercase hover:text-tinta">
                        {flexRender(h.column.columnDef.header, h.getContext())}
                        <span aria-hidden className="text-[10px]">{ord === 'asc' ? '▲' : ord === 'desc' ? '▼' : ''}</span>
                      </button>
                    ) : (
                      flexRender(h.column.columnDef.header, h.getContext())
                    )}
                  </th>
                )
              })}
            </tr>
          ))}
        </thead>
        <tbody>
          {linhas.map((r) => (
            <tr key={r.id} className={cx('border-b border-borda/70 last:border-0 hover:bg-slate-50/70', destaque?.(r.original) && 'bg-red-50/60 hover:bg-red-50')}>
              {r.getVisibleCells().map((c) => {
                const num = (c.column.columnDef.meta as { num?: boolean } | undefined)?.num
                return (
                  <td key={c.id} className={cx('px-3 py-2.5', num && 'num text-right')}>
                    {flexRender(c.column.columnDef.cell, c.getContext())}
                  </td>
                )
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

export function Paginacao({ pagina, total, tamanho, onMudar }: { pagina: number; total: number; tamanho: number; onMudar: (p: number) => void }) {
  const paginas = Math.max(1, Math.ceil(total / tamanho))
  return (
    <div className="mt-3 flex items-center justify-between text-sm text-suave">
      <span className="num">{total} registro(s)</span>
      <div className="flex items-center gap-2">
        <button type="button" disabled={pagina <= 1} onClick={() => onMudar(pagina - 1)} className="rounded-lg border border-borda bg-white px-3 py-1.5 disabled:opacity-40">Anterior</button>
        <span className="num">{pagina} / {paginas}</span>
        <button type="button" disabled={pagina >= paginas} onClick={() => onMudar(pagina + 1)} className="rounded-lg border border-borda bg-white px-3 py-1.5 disabled:opacity-40">Próxima</button>
      </div>
    </div>
  )
}
