import { useParams } from 'react-router-dom'
import { Cartao } from '../components/Cartao'
import { Seo } from '../components/Seo'
import { api, CATEGORIAS } from '../lib/api'
import { useFetch } from '../lib/useFetch'

export default function Categoria() {
  const { id = '' } = useParams()
  const nome = CATEGORIAS.find((c) => c.id === id)?.nome ?? id
  const { dados, erro, carregando } = useFetch(() => api.produtos(id), [id])
  return (
    <div className="wrap sec">
      <Seo titulo={`${nome} — DUO NUTRI`} descricao={`${nome} originais DUO NUTRI.`} />
      <h1>{nome}</h1>
      {carregando && <p>Carregando…</p>}
      {erro && <p role="alert">Não foi possível carregar os produtos.</p>}
      {dados?.length === 0 && <p>Nenhum produto nesta categoria ainda.</p>}
      <div className="pgrid">{dados?.map((p) => <Cartao key={p.slug} p={p} />)}</div>
    </div>
  )
}
