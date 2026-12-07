/**
 * Faixa no topo das telas do painel e de autenticação que deixa claro que o ambiente é de
 * homologação. Em produção (sem VITE_APP_ENV) não renderiza nada.
 */
const EnvironmentBadge = () => {
  // VITE_APP_ENV=homolog só no build de homologação (feature 024).
  if (import.meta.env.VITE_APP_ENV !== 'homolog') return null
  return (
    <div
      role="status"
      className="relative z-40 w-full bg-amber-300 px-4 py-1.5 text-center font-ui text-[12.5px] font-semibold text-amber-950"
    >
      Homologação: ambiente de testes. Os dados não são de produção.
    </div>
  )
}

export default EnvironmentBadge
