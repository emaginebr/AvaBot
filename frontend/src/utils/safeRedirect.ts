/**
 * Destino depois do login/cadastro (feature 023: volta ao convite). Só aceita caminhos internos
 * ("/algo", nunca "//host", "/\host" nem URLs absolutas) para não virar um redirecionamento aberto.
 */
export const safeRedirect = (value: string | null | undefined, fallback = '/admin'): string => {
  if (!value || !value.startsWith('/')) return fallback
  const second = value.charAt(1)
  if (second === '/' || second === '\\') return fallback
  return value
}

/** Sufixo `?redirect=...` para repassar o destino entre login e cadastro. */
export const redirectQuery = (redirect: string | null): string =>
  redirect ? `?redirect=${encodeURIComponent(redirect)}` : ''
