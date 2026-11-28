import { useEffect } from 'react'

export function Seo({ titulo, descricao }: { titulo: string; descricao?: string | null }) {
  useEffect(() => {
    const antes = document.title
    document.title = titulo
    const meta = document.querySelector('meta[name="description"]')
    const d = meta?.getAttribute('content')
    if (descricao) meta?.setAttribute('content', descricao)
    return () => { document.title = antes; if (d) meta?.setAttribute('content', d) }
  }, [titulo, descricao])
  return null
}
