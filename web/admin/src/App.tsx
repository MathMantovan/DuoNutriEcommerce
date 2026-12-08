import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect } from 'react'
import { Navigate, Route, Routes } from 'react-router-dom'
import { Layout } from './app/Layout'
import { MODULOS_PADRAO, REDIRECIONAMENTOS, moduloDoCaminho, type ModulosAtivos } from './app/nav'
import { Carregando } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import Inicio from './paginas/Inicio'
import Login from './paginas/Login'
import Catalogo from './modulos/loja/paginas/Catalogo'
import PedidosLoja from './modulos/loja/paginas/PedidosLoja'
import Inventario from './modulos/estoque/paginas/Inventario'
import Movimentacoes from './modulos/estoque/paginas/Movimentacoes'
import Pedidos from './modulos/vendas/paginas/Pedidos'
import VendasDiretas from './modulos/vendas/paginas/VendasDiretas'
import Canais from './modulos/vendas/paginas/Canais'
import Caixa from './modulos/financeiro/paginas/Caixa'
import Margem from './modulos/financeiro/paginas/Margem'
import Dre from './modulos/financeiro/paginas/Dre'
import Importacoes from './modulos/financeiro/paginas/Importacoes'
import Embalagem from './modulos/financeiro/paginas/Embalagem'
import Bling from './modulos/sistema/paginas/Bling'
import Sincronizacao from './modulos/sistema/paginas/Sincronizacao'

export default function App() {
  const qc = useQueryClient()
  const me = useQuery({
    queryKey: ['me'],
    queryFn: () => api.get<{ usuario: string; modulos?: Partial<ModulosAtivos> }>('/auth/me'),
    retry: false,
    staleTime: Infinity,
  })

  useEffect(() => {
    const aoDeslogar = () => qc.setQueryData(['me'], null)
    window.addEventListener('painel:nao-autenticado', aoDeslogar)
    return () => window.removeEventListener('painel:nao-autenticado', aoDeslogar)
  }, [qc])

  if (me.isPending) return <Carregando />
  if (me.isError || !me.data) return <Login />

  // Modulo desligado na API (Admin__Modulos__*) nao tem rota: o endereco cai no `*` e volta para o inicio.
  const modulos: ModulosAtivos = { ...MODULOS_PADRAO, ...me.data.modulos }

  // As rotas seguem os modulos de app/nav.ts: a raiz de cada modulo cai no seu primeiro item.
  return (
    <Routes>
      <Route element={<Layout usuario={me.data.usuario} modulos={modulos} />}>
        <Route index element={<Inicio />} />

        {modulos.loja && (
          <Route path="loja">
            <Route index element={<Navigate to="/loja/catalogo" replace />} />
            <Route path="catalogo" element={<Catalogo />} />
            <Route path="pedidos" element={<PedidosLoja />} />
          </Route>
        )}

        {modulos.estoque && (
          <Route path="estoque">
            <Route index element={<Navigate to="/estoque/inventario" replace />} />
            <Route path="inventario" element={<Inventario />} />
            <Route path="movimentacoes" element={<Movimentacoes />} />
          </Route>
        )}

        {modulos.vendas && (
          <Route path="vendas">
            <Route index element={<Navigate to="/vendas/pedidos" replace />} />
            <Route path="pedidos" element={<Pedidos />} />
            <Route path="diretas" element={<VendasDiretas />} />
            <Route path="canais" element={<Canais />} />
          </Route>
        )}

        {modulos.financeiro && (
          <Route path="financeiro">
            <Route index element={<Navigate to="/financeiro/caixa" replace />} />
            <Route path="caixa" element={<Caixa />} />
            <Route path="margem" element={<Margem />} />
            <Route path="dre" element={<Dre />} />
            <Route path="importacoes" element={<Importacoes />} />
            <Route path="embalagem" element={<Embalagem />} />
          </Route>
        )}

        {/* Sistema e a sala de maquinas: nao se desliga. */}
        <Route path="sistema">
          <Route index element={<Navigate to="/sistema/bling" replace />} />
          <Route path="bling" element={<Bling />} />
          <Route path="sincronizacao" element={<Sincronizacao />} />
        </Route>

        {/* Enderecos antigos so redirecionam se o modulo de destino estiver ligado. */}
        {Object.entries(REDIRECIONAMENTOS)
          .filter(([, novo]) => {
            const m = moduloDoCaminho(novo)
            return !m || modulos[m]
          })
          .map(([antigo, novo]) => (
            <Route key={antigo} path={antigo} element={<Navigate to={novo} replace />} />
          ))}

        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  )
}
