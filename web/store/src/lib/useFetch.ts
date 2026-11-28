import { useEffect, useState } from 'react'

export type Estado<T> = { dados?: T; erro?: Error; carregando: boolean }

export function useFetch<T>(fn: () => Promise<T>, deps: unknown[]): Estado<T> {
  const [s, setS] = useState<Estado<T>>({ carregando: true })
  useEffect(() => {
    let vivo = true
    setS({ carregando: true })
    fn().then((dados) => vivo && setS({ dados, carregando: false }), (erro) => vivo && setS({ erro, carregando: false }))
    return () => { vivo = false }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, deps)
  return s
}
