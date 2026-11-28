import { Link, NavLink } from 'react-router-dom'
import { CATEGORIAS } from '../lib/api'
import { totalItens, useCarrinho } from '../lib/cart'

export function Header() {
  const { itens } = useCarrinho()
  return (
    <>
      <div className="topbar mono"><span>Frete grátis acima de R$ [VALOR]</span><span>Até [X]x sem juros</span><span>Pix com desconto</span></div>
      <header className="header">
        <nav className="wrap nav">
          <Link to="/" aria-label="DUO NUTRI — início"><img src="/assets/logo-dark.png" alt="DUO NUTRI" height={30} /></Link>
          <div className="links">
            {CATEGORIAS.map((c) => <NavLink key={c.id} to={`/categoria/${c.id}`}>{c.nome}</NavLink>)}
          </div>
          <Link to="/carrinho" className="btn sacola" aria-label={`Sacola, ${totalItens(itens)} itens`}>Sacola <b>{totalItens(itens)}</b></Link>
        </nav>
      </header>
    </>
  )
}

export function Footer() {
  return (
    <footer className="footer">
      <div className="wrap">
        <img src="/assets/logo-light.png" alt="DUO NUTRI" height={26} />
        <p className="mono">DUO NUTRI · CNPJ [CNPJ] · [Endereço]</p>
        <p className="mono">Suplementos alimentares não substituem uma dieta equilibrada.</p>
      </div>
    </footer>
  )
}
