import { useQuery } from '@tanstack/react-query'
import { useMemo } from 'react'
import { Bar, BarChart, CartesianGrid, Cell, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { SeletorPeriodo, useIntervalo } from '@/compartilhado/componentes/Periodo'
import { Tabela } from '@/compartilhado/componentes/Tabela'
import { Aviso, Badge, Card, Carregando, ErroQuery, Kpi, Titulo } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { corCanal, dataBR, moeda, numero, percentual, variacao } from '@/compartilhado/lib/format'
import type { PontoSerie, Resumo, TopProduto } from '@/paginas/tipos'

export default function Visao() {
  const [iv, setIv] = useIntervalo('30d')
  const q = { de: iv.de, ate: iv.ate }
  const dias = (new Date(iv.ate).getTime() - new Date(iv.de).getTime()) / 86_400_000 + 1

  const resumo = useQuery({ queryKey: ['resumo', q], queryFn: () => api.get<Resumo>('/admin/inicio/resumo', q) })
  const serie = useQuery({ queryKey: ['serie', q, dias], queryFn: () => api.get<PontoSerie[]>('/admin/inicio/serie', { ...q, agrupamento: dias > 45 ? 'semana' : 'dia' }) })
  const top = useQuery({ queryKey: ['top', q], queryFn: () => api.get<TopProduto[]>('/admin/inicio/top-produtos', { ...q, limite: 10 }) })

  const { linhas, canais } = useMemo(() => {
    const porPeriodo = new Map<string, Record<string, number | string>>()
    const nomes = new Set<string>()
    for (const p of serie.data ?? []) {
      nomes.add(p.canal)
      const l = porPeriodo.get(p.periodo) ?? { periodo: p.periodo }
      l[p.canal] = p.faturamento
      porPeriodo.set(p.periodo, l)
    }
    return { linhas: [...porPeriodo.values()].sort((a, b) => String(a.periodo).localeCompare(String(b.periodo))), canais: [...nomes].sort() }
  }, [serie.data])

  const r = resumo.data
  return (
    <>
      <Titulo sub={r ? `${dataBR(r.de)} a ${dataBR(r.ate)}` : undefined} acao={<SeletorPeriodo valor={iv} onChange={setIv} />}>
        Visão geral
      </Titulo>

      {resumo.isPending && <Carregando />}
      {resumo.isError && <ErroQuery erro={resumo.error} />}
      {r && (
        <>
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
            <Kpi rotulo="Faturamento" valor={moeda(r.atual.faturamento)} variacao={variacao(r.atual.faturamento, r.anterior.faturamento)} />
            <Kpi rotulo="Margem líquida" valor={moeda(r.atual.margem)} variacao={variacao(r.atual.margem, r.anterior.margem)} nota={r.atual.margemPct != null ? `${percentual(r.atual.margemPct)} do faturamento` : undefined} />
            <Kpi rotulo="Pedidos" valor={numero(r.atual.pedidos)} variacao={variacao(r.atual.pedidos, r.anterior.pedidos)} />
            <Kpi rotulo="Ticket médio" valor={moeda(r.atual.ticketMedio)} variacao={variacao(r.atual.ticketMedio, r.anterior.ticketMedio)} />
            <Kpi rotulo="Itens vendidos" valor={numero(r.atual.itens)} variacao={variacao(r.atual.itens, r.anterior.itens)} />
          </div>

          {(r.atual.margemIncompleta || r.atual.origemTaxas !== 'real') && (
            <div className="mt-3">
              <Aviso tipo="info">
                A margem usa taxas <strong>{{ real: 'reais', estimado: 'estimadas', misto: 'reais e estimadas' }[r.atual.origemTaxas]}</strong>
                {r.atual.margemIncompleta && ', e há produtos sem custo cadastrado (a margem deles está incompleta)'}. Importe os relatórios dos marketplaces e cadastre os custos em Estoque para fechar o número.
              </Aviso>
            </div>
          )}

          <div className="mt-5 grid gap-5 lg:grid-cols-5">
            <Card titulo="Faturamento por canal ao longo do tempo" className="lg:col-span-3">
              {serie.isPending ? <Carregando /> : linhas.length === 0 ? <p className="py-10 text-center text-sm text-suave">Sem vendas no período.</p> : (
                <div className="h-72">
                  <ResponsiveContainer>
                    <LineChart data={linhas} margin={{ left: 0, right: 8, top: 8 }}>
                      <CartesianGrid stroke="#e4e8ee" vertical={false} />
                      <XAxis dataKey="periodo" tickFormatter={(v: string) => dataBR(v).slice(0, 5)} tick={{ fontSize: 12 }} stroke="#6b7686" />
                      <YAxis tickFormatter={(v: number) => (v >= 1000 ? `${(v / 1000).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} mil` : String(v))} tick={{ fontSize: 12 }} stroke="#6b7686" width={56} />
                      <Tooltip formatter={(v) => moeda(Number(v))} labelFormatter={(l) => dataBR(String(l))} />
                      <Legend />
                      {canais.map((c) => (
                        <Line key={c} type="linear" dataKey={c} stroke={corCanal(c)} strokeWidth={2} dot={false} connectNulls />
                      ))}
                    </LineChart>
                  </ResponsiveContainer>
                </div>
              )}
            </Card>

            <Card titulo="Faturamento por canal" className="lg:col-span-2">
              {r.atual.porCanal.length === 0 ? <p className="py-10 text-center text-sm text-suave">Sem vendas no período.</p> : (
                <div className="h-72">
                  <ResponsiveContainer>
                    <BarChart data={r.atual.porCanal} layout="vertical" margin={{ left: 8, right: 16 }}>
                      <CartesianGrid stroke="#e4e8ee" horizontal={false} />
                      <XAxis type="number" tickFormatter={(v: number) => (v >= 1000 ? `${Math.round(v / 1000)}k` : String(v))} tick={{ fontSize: 12 }} stroke="#6b7686" />
                      <YAxis type="category" dataKey="canal" width={118} tick={{ fontSize: 12 }} stroke="#6b7686" />
                      <Tooltip formatter={(v) => moeda(Number(v))} />
                      <Bar dataKey="faturamento" name="Faturamento" radius={[0, 4, 4, 0]}>
                        {r.atual.porCanal.map((c) => <Cell key={c.canal} fill={corCanal(c.canal)} />)}
                      </Bar>
                    </BarChart>
                  </ResponsiveContainer>
                </div>
              )}
            </Card>
          </div>

          <div className="mt-5 grid gap-5 lg:grid-cols-2">
            <Card titulo="Resumo por canal">
              <Tabela
                dados={r.atual.porCanal}
                vazio="Sem vendas no período."
                colunas={[
                  { accessorKey: 'canal', header: 'Canal', cell: (c) => <span className="inline-flex items-center gap-2"><span className="size-2.5 rounded-full" style={{ background: corCanal(c.getValue<string>()) }} />{c.getValue<string>()}</span> },
                  { accessorKey: 'pedidos', header: 'Pedidos', meta: { num: true } },
                  { accessorKey: 'faturamento', header: 'Faturamento', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
                  { accessorKey: 'ticketMedio', header: 'Ticket', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
                  { accessorKey: 'margem', header: 'Margem', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
                ]}
              />
            </Card>

            <Card titulo="Top 10 produtos" acao={<Badge>por receita</Badge>}>
              {top.isPending ? <Carregando /> : (
                <Tabela
                  dados={top.data ?? []}
                  vazio="Sem vendas no período."
                  colunas={[
                    { accessorKey: 'nome', header: 'Produto', cell: (c) => <span className="block max-w-64 truncate" title={c.getValue<string>()}>{c.getValue<string>()}</span> },
                    { accessorKey: 'quantidade', header: 'Qtd', meta: { num: true }, cell: (c) => numero(c.getValue<number>()) },
                    { accessorKey: 'receita', header: 'Receita', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
                  ]}
                />
              )}
            </Card>
          </div>
        </>
      )}
    </>
  )
}
