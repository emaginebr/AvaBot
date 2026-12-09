import { Navigate, Outlet, useLocation } from 'react-router-dom'
import { VERIFY_EMAIL_PATH } from '../../Services/AuthService'
import { useAuthStore } from '../../stores/useAuthStore'
import { redirectQuery } from '../../utils/safeRedirect'

interface ProtectedRouteProps {
  /**
   * Feature 036: aceita a conta com o e-mail ainda não confirmado (só a tela de confirmação).
   * Sem esta opção, a conta pendente vai para `/confirmar-email?redirect=<página pedida>`.
   */
  allowPendingEmail?: boolean
}

const ProtectedRoute = ({ allowPendingEmail = false }: ProtectedRouteProps) => {
  const isAuthenticated = useAuthStore((state) => state.isAuthenticated)
  const emailVerified = useAuthStore((state) => state.user?.emailVerified)
  const location = useLocation()

  if (!isAuthenticated) {
    return <Navigate to="/login" replace />
  }

  // Usuário guardado antes da feature 036 não tem o campo: conta como confirmado (a API decide).
  if (!allowPendingEmail && emailVerified === false) {
    return <Navigate to={`${VERIFY_EMAIL_PATH}${redirectQuery(`${location.pathname}${location.search}`)}`} replace />
  }

  return <Outlet />
}

export default ProtectedRoute
