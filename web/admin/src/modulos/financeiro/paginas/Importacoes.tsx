import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { Tabela } from '@/compartilhado/componentes/Tabela'
import { Aviso, Badge, Botao, Campo, Card, Carregando, Selecao, Titulo } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { dataHoraBR, moeda } from '@/compartilhado/lib/format'
import type { Canal } from '@/compartilhado/lib/tipos'
import type { ImportacaoLista, PreviaImportacao } from '@/modulos/financeiro/tipos'

export default function Importacoes() {
  const qc = useQueryClient()
  const input = useRef<HTMLInputElement>(null)
  const [canalId, setCanalId] = useState('')
  const [arquivo, setArquivo] = useState<File | null>(null)
  const [previa, setPrevia] = useState<PreviaImportacao | null>(null)
  const [concluido, setConcluido] = useState(false)

  const canais = useQuery({ queryKey: ['canais'], queryFn: () => api.get<Canal[]>('/admin/vendas/canais') })
  const historico = useQuery({ queryKey: ['importacoes'], queryFn: () => api.get<ImportacaoLista[]>('/admin/financeiro/importacoes') })
  const marketplaces = (canais.data ?? []).filter((c) => c.tipo === 'marketplace')
  const canalSel = marketplaces.find((c) => String(c.id) === canalId)

  const form = () => { const f = new FormData(); f.append('arquivo', arquivo!); return f }
  const gerarPrevia = useMutation({
    mutationFn: () => api.upload<PreviaImportacao>(`/admin/financeiro/importacoes/${canalId}`, form()),
    onSuccess: (p) => { setPrevia(p); setConcluido(false) },
  })
  const confirmar = useMutation({
    mutationFn: () => api.upload(`/admin/financeiro/importacoes/${canalId}`, form(), { confirmar: true }),
    onSuccess: () => {
      setConcluido(true); setPrevia(null); setArquivo(null)
      if (input.current) input.current.value = ''
      for (const k of ['importacoes', 'resumo', 'margem', 'financeiro']) qc.invalidateQueries({ queryKey: [k] })
    },
  })

  const reset = () => { setPrevia(null); setConcluido(false); gerarPrevia.reset(); confirmar.reset() }

  return (
    <>
      <Titulo sub="Importe o relatório de vendas do marketplace para trazer as taxas reais de cada pedido.">Importações</Titulo>

      <div className="grid gap-5 lg:grid-cols-5">
        <Card titulo="Importar relatório" className="lg:col-span-2 self-start">
          <div className="space-y-4">
            <Campo rotulo="Canal">
              <Selecao value={canalId} onChange={(e) => { setCanalId(e.target.value); reset() }}>
                <option value="">Selecione…</option>
                {marketplaces.map((c) => <option key={c.id} value={c.id}>{c.nome}{c.importavel ? '' : ' (em breve)'}</option>)}
              </Selecao>
            </Campo>
            {canalSel && !canalSel.importavel && (
              <Aviso tipo="info">O layout do relatório de <strong>{canalSel.nome}</strong> ainda não foi mapeado. Envie um relatório de exemplo para criar a importação.</Aviso>
            )}
            <Campo rotulo="Arquivo (.xlsx ou .csv)" dica="Use o relatório original do marketplace, com a coluna do número do pedido.">
              <input ref={input} type="file" accept=".xlsx,.xlsm,.csv" disabled={!canalSel?.importavel} className="block w-full text-sm file:mr-3 file:rounded-lg file:border-0 file:bg-slate-100 file:px-3 file:py-2 file:text-sm file:font-medium hover:file:bg-slate-200"
                onChange={(e) => { setArquivo(e.target.files?.[0] ?? null); reset() }} />
            </Campo>
            {gerarPrevia.isError && <Aviso tipo="erro">{(gerarPrevia.error as Error).message}</Aviso>}
            {confirmar.isError && <Aviso tipo="erro">{(confirmar.error as Error).message}</Aviso>}
            {concluido && <Aviso tipo="ok">Importação concluída. As taxas reais já entram na margem e no financeiro.</Aviso>}
            <Botao disabled={!arquivo || !canalSel?.importavel || gerarPrevia.isPending} onClick={() => gerarPrevia.mutate()} className="w-full">
              {gerarPrevia.isPending ? 'Lendo arquivo…' : 'Pré-visualizar'}
            </Botao>
          </div>
        </Card>

        <Card titulo="Pré-visualização" className="lg:col-span-3 self-start">
          {!previa ? <p className="py-8 text-center text-sm text-suave">Selecione um arquivo para ver o que será importado.</p> : (
            <div className="space-y-4">
              {previa.jaImportado && <Aviso tipo="alerta">Este arquivo já foi importado antes. Não é possível importá-lo de novo.</Aviso>}
              <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
                {[['Linhas lidas', previa.linhasLidas], ['Casadas com pedidos', previa.casadas], ['Sem correspondência', previa.semCorrespondencia], ['Total de taxas', moeda(previa.totalTaxas)]].map(([r, v]) => (
                  <div key={String(r)} className="rounded-lg bg-slate-50 p-3"><dt className="text-xs text-suave">{r}</dt><dd className="num mt-0.5 text-lg font-semibold">{v}</dd></div>
                ))}
              </dl>
              {previa.semCorrespondencia > 0 && (
                <Aviso tipo="alerta">
                  {previa.semCorrespondencia} linha(s) não encontraram pedido sincronizado e <strong>não serão aplicadas</strong>. Sincronize os pedidos e tente de novo. Exemplos: {previa.naoCasadas.slice(0, 5).map((n) => `${n.idPedido} (linha ${n.linha})`).join(', ')}
                </Aviso>
              )}
              <div className="flex justify-end gap-2">
                <Botao variante="neutro" onClick={reset}>Descartar</Botao>
                <Botao disabled={previa.jaImportado || previa.casadas === 0 || confirmar.isPending} onClick={() => confirmar.mutate()}>
                  {confirmar.isPending ? 'Importando…' : `Confirmar importação (${previa.casadas})`}
                </Botao>
              </div>
            </div>
          )}
        </Card>
      </div>

      <Card titulo="Histórico" className="mt-5">
        {historico.isPending ? <Carregando /> : (
          <Tabela
            dados={historico.data ?? []}
            vazio="Nenhuma importação feita ainda."
            colunas={[
              { accessorKey: 'criadoEm', header: 'Quando', cell: (c) => dataHoraBR(c.getValue<string>()) },
              { accessorKey: 'canal', header: 'Canal' },
              { accessorKey: 'arquivo', header: 'Arquivo' },
              { accessorKey: 'linhasLidas', header: 'Linhas', meta: { num: true } },
              { accessorKey: 'linhasOk', header: 'Aplicadas', meta: { num: true } },
              { accessorKey: 'linhasErro', header: 'Sem pedido', meta: { num: true }, cell: (c) => c.getValue<number>() > 0 ? <Badge cor="amarelo">{c.getValue<number>()}</Badge> : 0 },
            ]}
          />
        )}
      </Card>
    </>
  )
}
