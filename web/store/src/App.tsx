import { Route, Routes } from 'react-router-dom'
import { Footer, Header } from './components/Layout'
import { Intro } from './components/Intro'
import Carrinho from './pages/Carrinho'
import Categoria from './pages/Categoria'
import Checkout from './pages/Checkout'
import Home from './pages/Home'
import PaginaProduto from './pages/Produto'
import Pedido from './pages/Pedido'

export default function App() {
  return (
    <>
      <Intro />
      <Header />
      <main>
        <Routes>
          <Route index element={<Home />} />
          <Route path="categoria/:id" element={<Categoria />} />
          <Route path="produto/:slug" element={<PaginaProduto />} />
          <Route path="carrinho" element={<Carrinho />} />
          <Route path="checkout" element={<Checkout />} />
          <Route path="pedido/:numero" element={<Pedido />} />
          <Route path="*" element={<div className="wrap"><h1>Página não encontrada</h1></div>} />
        </Routes>
      </main>
      <Footer />
    </>
  )
}
