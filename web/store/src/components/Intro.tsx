import { useEffect, useRef, useState } from 'react'
import { startGL, stopGL } from '../lib/gl'

const CHAVE = 'duonutri.intro.vista'

/** Abertura 3D: aparece uma vez por sessao; some em ~9 s ou ao clicar em "Entrar". */
export function Intro() {
  const [fase, setFase] = useState<'ativa' | 'saindo' | 'fim'>(() => {
    try { return sessionStorage.getItem(CHAVE) ? 'fim' : 'ativa' } catch { return 'ativa' }
  })
  const canvas = useRef<HTMLCanvasElement>(null)

  useEffect(() => {
    if (fase !== 'ativa' || !canvas.current) return
    startGL(canvas.current)
    const t = setTimeout(() => setFase('saindo'), 9000)
    return () => { clearTimeout(t); stopGL() }
  }, [fase])

  useEffect(() => {
    if (fase !== 'saindo') return
    try { sessionStorage.setItem(CHAVE, '1') } catch { /* ignore */ }
    const t = setTimeout(() => setFase('fim'), 900)
    return () => clearTimeout(t)
  }, [fase])

  if (fase === 'fim') return null
  return (
    <div className={`intro${fase === 'saindo' ? ' saindo' : ''}`} role="dialog" aria-label="Abertura DUO NUTRI">
      <div className="intro-can"><canvas ref={canvas} role="img" aria-label="Pote DUO NUTRI prateado girando em 3D" /></div>
      <div className="mono intro-sub">Suplementação · Performance · Originalidade</div>
      <div className="intro-bar"><span /></div>
      <button className="btn" onClick={() => setFase('saindo')}>Entrar no site</button>
    </div>
  )
}
