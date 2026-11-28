import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect } from 'react'
import { Navigate, Route, Routes } from 'react-router-dom'
import { Layout } from './components/Layout'
import { Carregando } from './components/ui'
import { api } from './lib/api'
import Catalogo from './pages/Catalogo'
import Configuracoes from './pages/Configuracoes'
import Dre from './pages/Dre'
import Estoque from './pages/Estoque'
import Financeiro from './pages/Financeiro'
import Importacoes from './pages/Importacoes'
import Login from './pages/Login'
import Margem from './pages/Margem'
import Movimentacoes from './pages/Movimentacoes'
import Pedidos from './pages/Pedidos'
import PedidosLoja from './pages/PedidosLoja'
import VendasDiretas from './pages/VendasDiretas'
import Visao from './pages/Visao'

export default function App() {
  const qc = useQueryClient()
  const me = useQuery({ queryKey: ['me'], queryFn: () => api.get<{ usuario: string }>('/auth/me'), retry: false, staleTime: Infinity })

  useEffect(() => {
    const aoDeslogar = () => qc.setQueryData(['me'], null)
    window.addEventListener('painel:nao-autenticado', aoDeslogar)
    return () => window.removeEventListener('painel:nao-autenticado', aoDeslogar)
  }, [qc])

  if (me.isPending) return <Carregando />
  if (me.isError || !me.data) return <Login />

  return (
    <Routes>
      <Route element={<Layout usuario={me.data.usuario} />}>
        <Route index element={<Visao />} />
        <Route path="catalogo" element={<Catalogo />} />
        <Route path="estoque" element={<Estoque />} />
        <Route path="movimentacoes" element={<Movimentacoes />} />
        <Route path="vendas-diretas" element={<VendasDiretas />} />
        <Route path="pedidos" element={<Pedidos />} />
        <Route path="pedidos-loja" element={<PedidosLoja />} />
        <Route path="financeiro" element={<Financeiro />} />
        <Route path="dre" element={<Dre />} />
        <Route path="margem" element={<Margem />} />
        <Route path="importacoes" element={<Importacoes />} />
        <Route path="configuracoes" element={<Configuracoes />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  )
}
