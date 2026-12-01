import { useQuery } from '@tanstack/react-query'
import { SeletorPeriodo, useIntervalo } from '@/compartilhado/componentes/Periodo'
import { Aviso, Card, Carregando, ErroQuery, Titulo } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { moeda, percentual } from '@/compartilhado/lib/format'

type Dre = {
  receitaBruta: number; freteCobrado: number; reembolsos: number; receitaLiquida: number; cmv: number; lucroBruto: number
  taxasEComissoes: number; freteLogistica: number; impostos: number; embalagem: number; despesasOperacionais: number
  resultadoOperacional: number; margemOperacionalPct: number | null; cmvIncompleto: boolean; pedidos: number
  despesasPorCategoria: { rotulo: string; valor: number }[]; notas: string[]
}

function Linha({ rotulo, valor, negativo, forte }: { rotulo: string; valor: number; negativo?: boolean; forte?: boolean }) {
  return (
    <div className={`flex justify-between border-b border-borda/60 py-2 text-sm ${forte ? 'font-semibold' : ''}`}>
      <span>{negativo ? '(−) ' : ''}{rotulo}</span><span>{negativo ? moeda(-Math.abs(valor)) : moeda(valor)}</span>
    </div>
  )
}

export default function DrePagina() {
  const [iv, setIv] = useIntervalo()
  const q = useQuery({ queryKey: ['dre', iv.de, iv.ate], queryFn: () => api.get<Dre>('/admin/financeiro/dre', { de: iv.de, ate: iv.ate }) })
  const d = q.data
  return (
    <>
      <Titulo sub="Resultado por competência (data do pedido). Difere do Financeiro, que é caixa por lançamento." acao={<SeletorPeriodo valor={iv} onChange={setIv} />}>DRE</Titulo>
      {q.isPending && <Carregando />}
      {q.isError && <ErroQuery erro={q.error} />}
      {d && (
        <div className="grid gap-5 lg:grid-cols-3">
          <Card titulo={`Resultado · ${d.pedidos} pedido(s)`} className="lg:col-span-2">
            <Linha rotulo="Receita bruta de produtos" valor={d.receitaBruta} />
            <Linha rotulo="Frete cobrado do cliente" valor={d.freteCobrado} />
            <Linha rotulo="Reembolsos" valor={d.reembolsos} negativo />
            <Linha rotulo="Receita líquida" valor={d.receitaLiquida} forte />
            <Linha rotulo="CMV (custo no momento da venda)" valor={d.cmv} negativo />
            <Linha rotulo="Lucro bruto" valor={d.lucroBruto} forte />
            <Linha rotulo="Taxas e comissões" valor={d.taxasEComissoes} negativo />
            <Linha rotulo="Frete / logística" valor={d.freteLogistica} negativo />
            <Linha rotulo="Impostos sobre vendas" valor={d.impostos} negativo />
            <Linha rotulo="Embalagem" valor={d.embalagem} negativo />
            <Linha rotulo="Despesas operacionais" valor={d.despesasOperacionais} negativo />
            <Linha rotulo={`Resultado operacional (${percentual(d.margemOperacionalPct)})`} valor={d.resultadoOperacional} forte />
          </Card>
          <div className="space-y-4">
            <Card titulo="Despesas operacionais">
              {d.despesasPorCategoria.length === 0 && <p className="text-sm text-suave">Nenhuma despesa paga no período.</p>}
              {d.despesasPorCategoria.map((c) => <Linha key={c.rotulo} rotulo={c.rotulo} valor={c.valor} />)}
            </Card>
            {d.notas.map((n) => <Aviso key={n} tipo={n.includes('sem custo') || n.includes('estimada') ? 'alerta' : 'info'}>{n}</Aviso>)}
          </div>
        </div>
      )}
    </>
  )
}
