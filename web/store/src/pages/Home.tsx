import { useState } from 'react'
import { Link } from 'react-router-dom'
import { Cartao } from '../components/Cartao'
import { Seo } from '../components/Seo'
import { api, CATEGORIAS } from '../lib/api'
import { useFetch } from '../lib/useFetch'

export default function Home() {
  const { dados, erro, carregando } = useFetch(() => api.produtos(), [])
  const [filtro, setFiltro] = useState('todos')
  const lista = (dados ?? []).filter((p) => filtro === 'todos' || p.categoria === filtro)
  const [enviado, setEnviado] = useState(false)

  return (
    <>
      <Seo titulo="DUO NUTRI — Suplementos" descricao="Whey, creatina, pré-treino e vitaminas originais." />
      <section className="hero" style={{ backgroundImage: 'url(/assets/hero.jpg)' }}>
        <div className="wrap">
          <div className="glass">
            <span className="mono">Forma + função</span>
            <h1>Suplementação feita para performance.</h1>
            <p>Whey, creatina, pré-treino e vitaminas originais, com procedência e nota fiscal.</p>
            <Link to="/categoria/proteina" className="btn">Ver proteínas</Link>
          </div>
        </div>
      </section>

      <section className="wrap sec">
        <h2>Categorias</h2>
        <div className="cgrid">
          {CATEGORIAS.map((c) => <Link key={c.id} to={`/categoria/${c.id}`} className="cat"><span className="mono">{c.nome}</span></Link>)}
        </div>
      </section>

      <section className="wrap sec" id="produtos">
        <h2>Mais vendidos</h2>
        <div className="filtros">
          {[{ id: 'todos', nome: 'Todos' }, ...CATEGORIAS].map((c) => (
            <button key={c.id} className={`filtro${filtro === c.id ? ' ativo' : ''}`} onClick={() => setFiltro(c.id)}>{c.nome}</button>
          ))}
        </div>
        {carregando && <p>Carregando…</p>}
        {erro && <p role="alert">Não foi possível carregar os produtos. Tente novamente.</p>}
        {!carregando && !erro && lista.length === 0 && <p>Nenhum produto nesta categoria.</p>}
        <div className="pgrid">{lista.map((p) => <Cartao key={p.slug} p={p} />)}</div>
      </section>

      <section className="news">
        <div className="wrap">
          <h2>Receba novidades e ofertas</h2>
          <form onSubmit={(e) => { e.preventDefault(); setEnviado(true) }}>
            <input type="email" required placeholder="seu@email.com" aria-label="E-mail" />
            <button className="btn">{enviado ? 'Inscrito ✓' : 'Inscrever'}</button>
          </form>
        </div>
      </section>
    </>
  )
}
