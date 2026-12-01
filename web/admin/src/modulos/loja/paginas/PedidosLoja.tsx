import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Aviso, Badge, Botao, Card, Carregando, ErroQuery, Titulo, Vazio } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { dataHoraBR, moeda } from '@/compartilhado/lib/format'

type PedidoLoja = {
  id: number; numero: string; status: string; motivoStatus: string | null; nome: string; email: string; total: number; metodo: string
  criadoEm: string; pagoEm: string | null; blingStatus: 'Ok' | 'Pendente' | 'Erro'; blingErro: string | null
}
const COR_STATUS: Record<string, 'verde' | 'amarelo' | 'vermelho' | 'cinza'> = { Pago: 'verde', AguardandoPagamento: 'amarelo', Cancelado: 'cinza', Expirado: 'cinza', Reembolsado: 'vermelho' }
const COR_BLING = { Ok: 'verde', Pendente: 'amarelo', Erro: 'vermelho' } as const

export default function PedidosLoja() {
  const qc = useQueryClient()
  const q = useQuery({ queryKey: ['pedidos-loja'], queryFn: () => api.get<PedidoLoja[]>('/admin/loja/pedidos'), refetchInterval: 15_000 })
  const reenviar = useMutation({ mutationFn: (id: number) => api.post(`/admin/loja/pedidos/${id}/reenviar-bling`), onSuccess: () => qc.invalidateQueries({ queryKey: ['pedidos-loja'] }) })
  return (
    <>
      <Titulo sub="Checkout da loja própria: pagamento (Mercado Pago) e envio do pedido ao Bling.">Pedidos da loja</Titulo>
      {q.isPending && <Carregando />}
      {q.isError && <ErroQuery erro={q.error} />}
      {q.data?.length === 0 && <Vazio>Nenhum pedido ainda.</Vazio>}
      {q.data?.some((p) => p.status === 'Pago' && p.blingStatus !== 'Ok') && (
        <div className="mb-4"><Aviso tipo="alerta">Há pedidos pagos que ainda não chegaram ao Bling. Verifique o erro e reenvie.</Aviso></div>
      )}
      <div className="grid gap-3">
        {q.data?.map((p) => (
          <Card key={p.id}>
            <div className="flex flex-wrap items-center justify-between gap-3 text-sm">
              <div>
                <div className="font-medium">{p.numero} · {moeda(p.total)} · {p.metodo}</div>
                <div className="text-suave">{p.nome} · {p.email} · {dataHoraBR(p.criadoEm)}</div>
                {p.motivoStatus && <div className="text-suave">{p.motivoStatus}</div>}
                {p.blingErro && p.status === 'Pago' && <div className="text-suave">Bling: {p.blingErro}</div>}
              </div>
              <div className="flex items-center gap-2">
                <Badge cor={COR_STATUS[p.status] ?? 'cinza'}>{p.status}</Badge>
                {p.status === 'Pago' && <Badge cor={COR_BLING[p.blingStatus]}>Bling: {p.blingStatus}</Badge>}
                {p.status === 'Pago' && p.blingStatus !== 'Ok' && <Botao variante="neutro" onClick={() => reenviar.mutate(p.id)}>Reenviar</Botao>}
              </div>
            </div>
          </Card>
        ))}
      </div>
    </>
  )
}
