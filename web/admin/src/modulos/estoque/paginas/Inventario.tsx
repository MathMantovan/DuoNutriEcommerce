import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Tabela } from '@/compartilhado/componentes/Tabela'
import { Aviso, Badge, Botao, Card, Carregando, Entrada, ErroQuery, Titulo } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { dataHoraBR, moeda, numero } from '@/compartilhado/lib/format'
import type { EstoqueLinha } from '@/modulos/estoque/tipos'

/** Edição inline: clica no valor, edita, Enter salva, Esc cancela. */
function CelulaEditavel({ valor, onSalvar, formato, passo = 1, vazioTexto = '–' }: { valor: number | null; onSalvar: (v: number | null) => Promise<unknown>; formato: (v: number | null) => string; passo?: number; vazioTexto?: string }) {
  const [editando, setEditando] = useState(false)
  const [texto, setTexto] = useState('')
  const [erro, setErro] = useState<string | null>(null)

  const salvar = async () => {
    const v = texto.trim() === '' ? null : Number(texto.replace(',', '.'))
    if (v !== null && (Number.isNaN(v) || v < 0)) { setErro('Valor inválido'); return }
    try { await onSalvar(v); setEditando(false); setErro(null) } catch (e) { setErro(e instanceof Error ? e.message : 'Erro') }
  }

  if (!editando)
    return (
      <button type="button" onClick={() => { setTexto(valor == null ? '' : String(valor)); setEditando(true) }} title="Clique para editar" className="rounded px-1.5 py-0.5 hover:bg-slate-100">
        {valor == null ? <span className="text-suave">{vazioTexto}</span> : formato(valor)}
      </button>
    )
  return (
    <span className="inline-flex flex-col items-end">
      <Entrada autoFocus type="number" min={0} step={passo} value={texto} className="w-24 py-1 text-right" onChange={(e) => setTexto(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') void salvar(); if (e.key === 'Escape') setEditando(false) }} onBlur={() => void salvar()} />
      {erro && <span className="text-xs text-red-600">{erro}</span>}
    </span>
  )
}

export default function Estoque() {
  const qc = useQueryClient()
  const [apenasAbaixo, setApenasAbaixo] = useState(false)
  const [busca, setBusca] = useState('')
  const lista = useQuery({ queryKey: ['estoque', apenasAbaixo], queryFn: () => api.get<EstoqueLinha[]>('/admin/estoque/saldos', { abaixoMinimo: apenasAbaixo }) })
  const invalidar = () => qc.invalidateQueries({ queryKey: ['estoque'] })
  const minimo = useMutation({ mutationFn: ({ id, v }: { id: number; v: number | null }) => api.put(`/admin/estoque/produtos/${id}/estoque-minimo`, { minimo: v ?? 0 }), onSuccess: invalidar })
  const custo = useMutation({ mutationFn: ({ id, v }: { id: number; v: number | null }) => api.put(`/admin/estoque/produtos/${id}/custo`, { custo: v }), onSuccess: invalidar })

  const dados = lista.data ?? []
  const abaixo = dados.filter((d) => d.abaixoDoMinimo).length
  const semCusto = dados.filter((d) => d.precoCusto == null).length

  return (
    <>
      {/* Puxar saldo agora aciona o job do modulo Sistema: a maquina de sync e compartilhada. */}
      <Titulo sub="Saldo vem do Bling (fonte única do estoque). Mínimo e custo são cadastrados aqui." acao={<Botao variante="neutro" onClick={() => api.post('/admin/sistema/sync/estoque')}>Atualizar saldos</Botao>}>
        Inventário
      </Titulo>

      <div className="mb-4 flex flex-wrap items-center gap-3">
        <Entrada placeholder="Buscar por SKU ou nome…" value={busca} onChange={(e) => setBusca(e.target.value)} className="max-w-xs" aria-label="Buscar produto" />
        <label className="inline-flex cursor-pointer items-center gap-2 text-sm">
          <input type="checkbox" checked={apenasAbaixo} onChange={(e) => setApenasAbaixo(e.target.checked)} className="size-4 accent-marca-600" />
          Somente abaixo do mínimo
        </label>
        {abaixo > 0 && <Badge cor="vermelho">{abaixo} abaixo do mínimo</Badge>}
        {semCusto > 0 && <Badge cor="amarelo" title="A margem destes produtos fica incompleta">{semCusto} sem custo</Badge>}
      </div>

      {lista.isPending && <Carregando />}
      {lista.isError && <ErroQuery erro={lista.error} />}
      {(minimo.isError || custo.isError) && <div className="mb-3"><Aviso tipo="erro">{((minimo.error ?? custo.error) as Error).message}</Aviso></div>}

      {lista.data && (
        <Card>
          <Tabela
            dados={dados}
            filtro={busca}
            vazio="Nenhum produto encontrado. Sincronize os produtos em Configurações."
            destaque={(l) => l.abaixoDoMinimo}
            tamanhoInicial={[{ id: 'abaixoDoMinimo', desc: true }]}
            colunas={[
              { accessorKey: 'sku', header: 'SKU' },
              { accessorKey: 'nome', header: 'Produto', cell: (c) => <span className="block max-w-72 truncate" title={c.getValue<string>()}>{c.getValue<string>()}</span> },
              { accessorKey: 'saldo', header: 'Saldo', meta: { num: true }, cell: (c) => <strong>{numero(c.getValue<number>())}</strong> },
              { accessorKey: 'estoqueMinimo', header: 'Mínimo', meta: { num: true }, cell: (c) => <CelulaEditavel valor={c.getValue<number>()} formato={(v) => numero(v)} onSalvar={(v) => minimo.mutateAsync({ id: c.row.original.produtoId, v })} /> },
              { accessorKey: 'mediaDiaria30d', header: 'Média/dia (30d)', meta: { num: true }, cell: (c) => numero(c.getValue<number>()) },
              { accessorKey: 'diasCobertura', header: 'Cobertura', meta: { num: true }, sortUndefined: 'last', cell: (c) => { const v = c.getValue<number | null>(); return v == null ? <span className="text-suave">sem vendas</span> : `${numero(v)} d` } },
              { accessorKey: 'precoCusto', header: 'Custo unit.', meta: { num: true }, cell: (c) => <CelulaEditavel valor={c.getValue<number | null>()} passo={0.01} formato={(v) => moeda(v)} vazioTexto="cadastrar" onSalvar={(v) => custo.mutateAsync({ id: c.row.original.produtoId, v })} /> },
              { accessorKey: 'abaixoDoMinimo', header: 'Situação', cell: (c) => (c.getValue<boolean>() ? <Badge cor="vermelho">Abaixo do mínimo</Badge> : <Badge cor="verde">OK</Badge>) },
              { accessorKey: 'saldoAtualizadoEm', header: 'Atualizado', cell: (c) => <span className="text-suave">{dataHoraBR(c.getValue<string | null>())}</span> },
            ]}
          />
        </Card>
      )}
    </>
  )
}
