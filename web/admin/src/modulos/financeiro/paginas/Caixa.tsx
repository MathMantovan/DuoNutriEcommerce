import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Bar, BarChart, CartesianGrid, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { SeletorPeriodo, useIntervalo } from '@/compartilhado/componentes/Periodo'
import { Paginacao, Tabela } from '@/compartilhado/componentes/Tabela'
import { Aviso, Badge, Botao, Campo, Card, Carregando, Entrada, ErroQuery, Kpi, Modal, Selecao, Titulo } from '@/compartilhado/componentes/ui'
import { api, urlApi } from '@/compartilhado/lib/api'
import { dataBR, hojeISO, moeda, percentual } from '@/compartilhado/lib/format'
import type { Pagina } from '@/compartilhado/lib/tipos'
import type { Categoria, Lancamento, MesFluxo, ResumoFinanceiro } from '@/modulos/financeiro/tipos'

const MESES = ['Jan', 'Fev', 'Mar', 'Abr', 'Mai', 'Jun', 'Jul', 'Ago', 'Set', 'Out', 'Nov', 'Dez']
const COR_STATUS = { Pago: 'verde', Pendente: 'amarelo', Cancelado: 'cinza' } as const

interface Form { id?: number; data: string; categoriaId: string; descricao: string; contraparte: string; valor: string; status: 'Pago' | 'Pendente'; observacao: string }
const formVazio = (): Form => ({ data: hojeISO(), categoriaId: '', descricao: '', contraparte: '', valor: '', status: 'Pago', observacao: '' })

export default function Financeiro() {
  const qc = useQueryClient()
  const [iv, setIv] = useIntervalo('30d')
  const [pagina, setPagina] = useState(1)
  const [tipo, setTipo] = useState('')
  const [form, setForm] = useState<Form | null>(null)
  const q = { de: iv.de, ate: iv.ate }
  const ano = Number(iv.ate.slice(0, 4))

  const resumo = useQuery({ queryKey: ['financeiro', 'resumo', q], queryFn: () => api.get<ResumoFinanceiro>('/admin/financeiro/resumo', q) })
  const fluxo = useQuery({ queryKey: ['financeiro', 'fluxo', ano], queryFn: () => api.get<MesFluxo[]>('/admin/financeiro/fluxo-mensal', { ano }) })
  const cats = useQuery({ queryKey: ['financeiro', 'categorias'], queryFn: () => api.get<Categoria[]>('/admin/financeiro/categorias') })
  const lista = useQuery({ queryKey: ['financeiro', 'lancamentos', q, pagina, tipo], queryFn: () => api.get<Pagina<Lancamento>>('/admin/financeiro/lancamentos', { ...q, tipo, pagina, tamanho: 20 }) })

  const invalidar = () => qc.invalidateQueries({ queryKey: ['financeiro'] })
  const salvar = useMutation({
    mutationFn: (f: Form) => {
      const corpo = { data: f.data, categoriaId: Number(f.categoriaId), descricao: f.descricao, contraparte: f.contraparte || null, valor: Number(f.valor.replace(',', '.')), status: f.status, observacao: f.observacao || null }
      return f.id ? api.put(`/admin/financeiro/lancamentos/${f.id}`, corpo) : api.post('/admin/financeiro/lancamentos', corpo)
    },
    onSuccess: () => { setForm(null); invalidar() },
  })
  const excluir = useMutation({ mutationFn: (id: number) => api.del(`/admin/financeiro/lancamentos/${id}`), onSuccess: invalidar })

  const enviar = (e: FormEvent) => { e.preventDefault(); if (form) salvar.mutate(form) }
  const r = resumo.data
  const dadosFluxo = (fluxo.data ?? []).map((m) => ({ mes: MESES[m.mes - 1], Entradas: m.entradas, Saídas: m.saidas }))

  return (
    <>
      <Titulo sub="Receitas e despesas realizadas (lançamentos pagos). Vendas dos canais entram automaticamente." acao={
        <div className="flex flex-wrap items-center gap-2">
          <SeletorPeriodo valor={iv} onChange={(i) => { setIv(i); setPagina(1) }} />
          <a href={urlApi('/admin/financeiro/exportar', q)} className="inline-flex items-center rounded-lg border border-borda bg-white px-3.5 py-2 text-sm font-medium hover:bg-slate-50">Exportar xlsx</a>
        </div>
      }>
        Caixa
      </Titulo>

      {resumo.isPending && <Carregando />}
      {resumo.isError && <ErroQuery erro={resumo.error} />}
      {r && (
        <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
          <Kpi rotulo="Receitas" valor={moeda(r.receitas)} nota={r.pendenteReceber > 0 ? `+ ${moeda(r.pendenteReceber)} a receber` : undefined} />
          <Kpi rotulo="Despesas" valor={moeda(r.despesas)} nota={r.pendentePagar > 0 ? `+ ${moeda(r.pendentePagar)} a pagar` : undefined} />
          <Kpi rotulo="Saldo do período" valor={moeda(r.saldo)} />
          <Kpi rotulo="Margem" valor={percentual(r.margemPct)} nota="saldo ÷ receitas" />
          <Kpi rotulo="Ticket médio" valor={moeda(r.ticketMedio)} nota="vendas dos canais" />
        </div>
      )}

      <div className="mt-5 grid gap-5 lg:grid-cols-2">
        <Card titulo="Totais por categoria">
          {r && (
            <Tabela
              dados={r.categorias}
              vazio="Sem lançamentos no período."
              colunas={[
                { accessorKey: 'categoria', header: 'Categoria' },
                { accessorKey: 'total', header: 'Total', meta: { num: true }, cell: (c) => <span className={c.row.original.tipo === 'Entrada' ? 'text-marca-700' : 'text-red-700'}>{c.row.original.tipo === 'Saida' ? '−' : ''}{moeda(c.getValue<number>())}</span> },
                { accessorKey: 'pctDoTotal', header: '% do tipo', meta: { num: true }, cell: (c) => percentual(c.getValue<number>()) },
              ]}
            />
          )}
        </Card>
        <Card titulo={`Fluxo de caixa mensal ${ano}`}>
          <div className="h-64">
            <ResponsiveContainer>
              <BarChart data={dadosFluxo}>
                <CartesianGrid stroke="#e4e8ee" vertical={false} />
                <XAxis dataKey="mes" tick={{ fontSize: 12 }} stroke="#6b7686" />
                <YAxis tickFormatter={(v: number) => (v >= 1000 ? `${Math.round(v / 1000)}k` : String(v))} tick={{ fontSize: 12 }} stroke="#6b7686" width={44} />
                <Tooltip formatter={(v) => moeda(Number(v))} />
                <Legend />
                <Bar dataKey="Entradas" fill="#1f9d63" radius={[3, 3, 0, 0]} />
                <Bar dataKey="Saídas" fill="#d6544a" radius={[3, 3, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          </div>
          <div className="mt-3 overflow-x-auto">
            <table className="num w-full min-w-max text-xs">
              <thead><tr className="text-left text-suave"><th className="py-1 pr-3">Mês</th><th className="pr-3 text-right">Resultado</th><th className="pr-3 text-right">Margem</th><th className="text-right">Operações</th></tr></thead>
              <tbody>{(fluxo.data ?? []).filter((m) => m.operacoes > 0).map((m: MesFluxo) => (
                <tr key={m.mes} className="border-t border-borda/60"><td className="py-1 pr-3">{MESES[m.mes - 1]}</td><td className="pr-3 text-right">{moeda(m.resultado)}</td><td className="pr-3 text-right">{percentual(m.margemPct)}</td><td className="text-right">{m.operacoes}</td></tr>
              ))}</tbody>
            </table>
          </div>
        </Card>
      </div>

      <Card className="mt-5" titulo="Lançamentos" acao={
        <div className="flex items-center gap-2">
          <Selecao value={tipo} onChange={(e) => { setTipo(e.target.value); setPagina(1) }} className="py-1.5" aria-label="Tipo">
            <option value="">Todos</option><option value="Entrada">Entradas</option><option value="Saida">Saídas</option>
          </Selecao>
          <Botao onClick={() => setForm(formVazio())}>+ Novo lançamento</Botao>
        </div>
      }>
        {lista.isPending && <Carregando />}
        {lista.data && (
          <>
            <Tabela
              dados={lista.data.itens}
              vazio="Nenhum lançamento no período."
              colunas={[
                { accessorKey: 'data', header: 'Data', cell: (c) => dataBR(c.getValue<string>()) },
                { accessorKey: 'tipo', header: 'Tipo', cell: (c) => c.getValue<string>() === 'Entrada' ? 'Entrada' : 'Saída' },
                { accessorKey: 'categoria', header: 'Categoria' },
                { accessorKey: 'descricao', header: 'Descrição', cell: (c) => <span className="block max-w-72 truncate" title={c.getValue<string>()}>{c.getValue<string>()}</span> },
                { accessorKey: 'contraparte', header: 'Fornecedor/Cliente', cell: (c) => c.getValue<string | null>() ?? '–' },
                { accessorKey: 'valor', header: 'Valor', meta: { num: true }, cell: (c) => <span className={c.row.original.tipo === 'Entrada' ? 'text-marca-700' : 'text-red-700'}>{c.row.original.tipo === 'Saida' ? '−' : ''}{moeda(c.getValue<number>())}</span> },
                { accessorKey: 'status', header: 'Status', cell: (c) => <Badge cor={COR_STATUS[c.getValue<Lancamento['status']>()]}>{c.getValue<string>()}</Badge> },
                { id: 'acoes', header: '', enableSorting: false, cell: (c) => c.row.original.emEmbalagem
                  ? <Badge cor="azul" title="Este lançamento virou estoque em Financeiro › Embalagem. Enquanto for a origem daquele estoque, não pode ser alterado nem excluído.">em embalagem</Badge>
                  : c.row.original.origem === 'Manual'
                  ? <span className="flex gap-3 text-sm">
                      <button type="button" className="text-marca-700 hover:underline" onClick={() => { const l = c.row.original; setForm({ id: l.id, data: l.data, categoriaId: String(l.categoriaId), descricao: l.descricao, contraparte: l.contraparte ?? '', valor: String(l.valor), status: l.status === 'Cancelado' ? 'Pago' : l.status, observacao: l.observacao ?? '' }) }}>Editar</button>
                      <button type="button" className="text-red-700 hover:underline" onClick={() => { if (confirm('Excluir este lançamento?')) excluir.mutate(c.row.original.id) }}>Excluir</button>
                    </span>
                  : <span className="text-xs text-suave" title="Gerado automaticamente a partir dos pedidos ou movimentações">automático</span> },
              ]}
            />
            <Paginacao pagina={pagina} total={lista.data.total} tamanho={20} onMudar={setPagina} />
          </>
        )}
      </Card>

      <Modal aberto={!!form} titulo={form?.id ? 'Editar lançamento' : 'Novo lançamento'} onFechar={() => setForm(null)}>
        {form && (
          <form onSubmit={enviar} className="space-y-3.5">
            <div className="grid grid-cols-2 gap-3">
              <Campo rotulo="Data"><Entrada type="date" required value={form.data} onChange={(e) => setForm({ ...form, data: e.target.value })} /></Campo>
              <Campo rotulo="Valor (R$)"><Entrada type="number" required min={0.01} step="0.01" value={form.valor} onChange={(e) => setForm({ ...form, valor: e.target.value })} /></Campo>
            </div>
            <Campo rotulo="Categoria">
              <Selecao required value={form.categoriaId} onChange={(e) => setForm({ ...form, categoriaId: e.target.value })}>
                <option value="">Selecione…</option>
                <optgroup label="Receitas">{cats.data?.filter((c) => c.tipo === 'Entrada').map((c) => <option key={c.id} value={c.id}>{c.nome}</option>)}</optgroup>
                <optgroup label="Despesas">{cats.data?.filter((c) => c.tipo === 'Saida').map((c) => <option key={c.id} value={c.id}>{c.nome}</option>)}</optgroup>
              </Selecao>
            </Campo>
            <Campo rotulo="Descrição"><Entrada required value={form.descricao} onChange={(e) => setForm({ ...form, descricao: e.target.value })} /></Campo>
            <Campo rotulo="Fornecedor ou cliente"><Entrada value={form.contraparte} onChange={(e) => setForm({ ...form, contraparte: e.target.value })} /></Campo>
            <div className="grid grid-cols-2 gap-3">
              <Campo rotulo="Status"><Selecao value={form.status} onChange={(e) => setForm({ ...form, status: e.target.value as Form['status'] })}><option>Pago</option><option>Pendente</option></Selecao></Campo>
              <Campo rotulo="Observações"><Entrada value={form.observacao} onChange={(e) => setForm({ ...form, observacao: e.target.value })} /></Campo>
            </div>
            {salvar.isError && <Aviso tipo="erro">{(salvar.error as Error).message}</Aviso>}
            <div className="flex justify-end gap-2 pt-1">
              <Botao variante="neutro" onClick={() => setForm(null)}>Cancelar</Botao>
              <Botao type="submit" disabled={salvar.isPending}>{salvar.isPending ? 'Salvando…' : 'Salvar'}</Botao>
            </div>
          </form>
        )}
      </Modal>
    </>
  )
}
