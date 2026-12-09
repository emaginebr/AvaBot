import { create } from 'zustand'
import { AuthService } from '../Services/AuthService'
import type {
  AuthCredentials,
  AuthResultInfo,
  EmailVerificationChangeEmailResultInfo,
  EmailVerificationFailureInfo,
  EmailVerificationResult,
  EmailVerificationSendInfo,
  PasswordChangeInfo,
  RegisterInfo,
  UserInfo,
} from '../types/auth'
import type { Result } from '../types/result'

interface AuthStoreState {
  token: string | null
  user: UserInfo | null
  isAuthenticated: boolean
  login: (credentials: AuthCredentials) => Promise<Result<AuthResultInfo>>
  register: (info: RegisterInfo) => Promise<Result<AuthResultInfo>>
  logout: () => void
  refreshUser: () => Promise<void>
  updateName: (name: string) => Promise<Result<UserInfo>>
  changePassword: (info: PasswordChangeInfo) => Promise<Result<null>>
  /** Feature 036: confirma o e-mail com o código de 6 dígitos. */
  confirmEmail: (code: string) => Promise<EmailVerificationResult<UserInfo, EmailVerificationFailureInfo>>
  /** Feature 036: envia um código novo. */
  resendCode: () => Promise<EmailVerificationResult<EmailVerificationSendInfo, EmailVerificationSendInfo>>
  /** Feature 036: troca o e-mail da conta pendente (e envia um código para o novo). */
  changeEmail: (
    email: string,
  ) => Promise<EmailVerificationResult<EmailVerificationChangeEmailResultInfo, EmailVerificationSendInfo>>
  /** Feature 036: marca o usuário atual como confirmado/pendente (ex.: 409 "já confirmado"). */
  setEmailVerified: (verified: boolean) => void
  getAuthHeaders: () => HeadersInit
}

export const useAuthStore = create<AuthStoreState>((set, get) => ({
  token: AuthService.getToken(),
  user: AuthService.getUser(),
  isAuthenticated: AuthService.isAuthenticated(),

  login: async (credentials) => {
    const result = await AuthService.login(credentials)
    if (result.sucesso && result.dados?.token) {
      set({ token: result.dados.token, user: result.dados.user, isAuthenticated: true })
    }
    return result
  },

  register: async (info) => {
    const result = await AuthService.register(info)
    if (result.sucesso && result.dados?.token) {
      set({ token: result.dados.token, user: result.dados.user, isAuthenticated: true })
    }
    return result
  },

  logout: () => {
    AuthService.logout()
    set({ token: null, user: null, isAuthenticated: false })
  },

  refreshUser: async () => {
    const result = await AuthService.me()
    if (result.sucesso && result.dados) set({ user: result.dados })
  },

  updateName: async (name) => {
    const result = await AuthService.updateMe(name)
    if (result.sucesso && result.dados) set({ user: result.dados })
    return result
  },

  changePassword: (info) => AuthService.changePassword(info),

  confirmEmail: async (code) => {
    const result = await AuthService.confirmEmail(code)
    if (result.sucesso && result.dados) set({ user: result.dados })
    return result
  },

  resendCode: () => AuthService.resendEmailCode(),

  changeEmail: async (email) => {
    const result = await AuthService.changePendingEmail(email)
    if (result.sucesso && result.dados?.user) set({ user: result.dados.user })
    return result
  },

  setEmailVerified: (verified) => {
    const user = get().user
    if (!user) return
    const next = { ...user, emailVerified: verified }
    localStorage.setItem('avabot:auth-user', JSON.stringify(next))
    set({ user: next })
  },

  getAuthHeaders: () => AuthService.getAuthHeaders(),
}))
