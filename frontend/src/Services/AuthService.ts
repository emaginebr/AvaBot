import type {
  AuthCredentials,
  AuthResultInfo,
  EmailVerificationChangeEmailResultInfo,
  EmailVerificationFailureInfo,
  EmailVerificationResult,
  EmailVerificationSendInfo,
  EmailVerificationStatusInfo,
  ForgotPasswordInfo,
  PasswordChangeInfo,
  RegisterInfo,
  ResetPasswordInfo,
  UserInfo,
} from '../types/auth'
import type { Result } from '../types/result'

const AUTH_STORAGE_KEY = 'avabot:auth-token'
const USER_STORAGE_KEY = 'avabot:auth-user'
const getApiUrl = () => import.meta.env.VITE_API_URL

/** Código do 403 de conta com e-mail ainda não confirmado (feature 036). */
export const EMAIL_NOT_VERIFIED_CODE = 'email_not_verified'
/** Rota da tela de confirmação do e-mail (feature 036). */
export const VERIFY_EMAIL_PATH = '/confirmar-email'

const siteBase = () => import.meta.env.VITE_SITE_BASENAME ?? ''

const loginPath = (expired: boolean) => {
  const base = `${siteBase()}/login`
  return expired ? `${base}?expired=1` : base
}

const storeUser = (user: UserInfo) => localStorage.setItem(USER_STORAGE_KEY, JSON.stringify(user))

// Feature 036: o 403 "email_not_verified" leva à tela de confirmação, guardando a página de origem.
let redirectingToVerification = false
const redirectToEmailVerification = () => {
  if (redirectingToVerification) return
  const base = siteBase()
  const path = window.location.pathname
  const inApp = base && path.startsWith(base) ? path.slice(base.length) || '/' : path
  if (inApp.startsWith(VERIFY_EMAIL_PATH)) return
  redirectingToVerification = true
  const user = AuthService.getUser()
  if (user) storeUser({ ...user, emailVerified: false })
  const target = `${inApp}${window.location.search}`
  window.location.href = `${base}${VERIFY_EMAIL_PATH}?redirect=${encodeURIComponent(target)}`
}

const checkEmailNotVerified = (response: Response) => {
  response
    .clone()
    .json()
    .then((body: { codigo?: string } | null) => {
      if (body?.codigo === EMAIL_NOT_VERIFIED_CODE) redirectToEmailVerification()
    })
    .catch(() => {
      // Corpo não é JSON: é outro 403.
    })
}

// Feature 036: respostas da confirmação mantêm status e `dados` também nos erros.
const verificationResult = async <T, F = unknown>(
  response: Response,
  action: string,
): Promise<EmailVerificationResult<T, F>> => {
  if (AuthService.handleUnauthorized(response)) {
    return { sucesso: false, status: 401, mensagem: 'Sessão expirada', erros: [], dados: null, falha: null }
  }
  let body: { sucesso?: boolean; mensagem?: string; erros?: string[]; dados?: unknown } | null = null
  try {
    body = await response.json()
  } catch {
    /* não é JSON */
  }
  if (!response.ok || !body?.sucesso) {
    const mensagem = body?.mensagem || `Erro ${response.status}: ${response.statusText}`
    console.warn(`[AuthService] ${action} — HTTP ${response.status}: ${mensagem}`)
    return {
      sucesso: false,
      status: response.status,
      mensagem,
      erros: body?.erros ?? [],
      dados: null,
      falha: (body?.dados as F | undefined) ?? null,
    }
  }
  console.log(`[AuthService] ${action} — OK`)
  return {
    sucesso: true,
    status: response.status,
    mensagem: body.mensagem ?? '',
    erros: body.erros ?? [],
    dados: (body.dados as T | undefined) ?? null,
    falha: null,
  }
}

const clearStorage = () => {
  localStorage.removeItem(AUTH_STORAGE_KEY)
  localStorage.removeItem(USER_STORAGE_KEY)
}

const storeAuth = (data: AuthResultInfo) => {
  localStorage.setItem(AUTH_STORAGE_KEY, data.token)
  localStorage.setItem(USER_STORAGE_KEY, JSON.stringify(data.user))
}

// Le o "exp" do payload do JWT sem biblioteca (research R7). Null quando ilegivel.
const readTokenExpiration = (token: string): number | null => {
  try {
    const payload = token.split('.')[1]
    if (!payload) return null
    const base64 = payload.replace(/-/g, '+').replace(/_/g, '/')
    const padded = base64 + '='.repeat((4 - (base64.length % 4)) % 4)
    const decoded = JSON.parse(atob(padded)) as { exp?: number }
    return typeof decoded.exp === 'number' ? decoded.exp : null
  } catch {
    return null
  }
}

const failure = <T>(mensagem: string, erros: string[] = []): Result<T> =>
  ({ sucesso: false, mensagem, erros, dados: null as T })

// Respostas da API de auth: nunca registrar o corpo (pode trazer token) nem senhas no console.
const parseResult = async <T>(response: Response, action: string): Promise<Result<T>> => {
  let data: Result<T> | null = null
  try { data = await response.json() } catch { /* nao e JSON */ }

  if (!response.ok) {
    const mensagem = data?.mensagem || `Erro ${response.status}: ${response.statusText}`
    console.warn(`[AuthService] ${action} — HTTP ${response.status}: ${mensagem}`)
    return failure<T>(mensagem, data?.erros ?? [])
  }

  if (!data) return failure<T>('Resposta invalida do servidor')
  console.log(`[AuthService] ${action} — OK`)
  return data
}

const authenticatedResult = async <T>(response: Response, action: string): Promise<Result<T>> => {
  if (AuthService.handleUnauthorized(response)) {
    console.warn(`[AuthService] ${action} — 401, redirecionando para login`)
    return failure<T>('Sessão expirada')
  }
  return parseResult<T>(response, action)
}

export const AuthService = {
  login: async (credentials: AuthCredentials): Promise<Result<AuthResultInfo>> => {
    console.log('[AuthService] login — POST /auth/login')
    const response = await fetch(`${getApiUrl()}/auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(credentials),
    })

    const result = await parseResult<AuthResultInfo>(response, 'login')
    if (result.sucesso && result.dados?.token) storeAuth(result.dados)
    return result
  },

  register: async (info: RegisterInfo): Promise<Result<AuthResultInfo>> => {
    console.log('[AuthService] register — POST /auth/register')
    const response = await fetch(`${getApiUrl()}/auth/register`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(info),
    })

    const result = await parseResult<AuthResultInfo>(response, 'register')
    if (result.sucesso && result.dados?.token) storeAuth(result.dados)
    return result
  },

  me: async (): Promise<Result<UserInfo>> => {
    console.log('[AuthService] me — GET /auth/me')
    const response = await fetch(`${getApiUrl()}/auth/me`, { headers: AuthService.getAuthHeaders() })
    const result = await authenticatedResult<UserInfo>(response, 'me')
    if (result.sucesso && result.dados) localStorage.setItem(USER_STORAGE_KEY, JSON.stringify(result.dados))
    return result
  },

  updateMe: async (name: string): Promise<Result<UserInfo>> => {
    console.log('[AuthService] updateMe — PUT /auth/me')
    const response = await fetch(`${getApiUrl()}/auth/me`, {
      method: 'PUT',
      headers: AuthService.getAuthHeaders(),
      body: JSON.stringify({ name }),
    })
    const result = await authenticatedResult<UserInfo>(response, 'updateMe')
    if (result.sucesso && result.dados) localStorage.setItem(USER_STORAGE_KEY, JSON.stringify(result.dados))
    return result
  },

  changePassword: async (info: PasswordChangeInfo): Promise<Result<null>> => {
    console.log('[AuthService] changePassword — PUT /auth/me/password')
    const response = await fetch(`${getApiUrl()}/auth/me/password`, {
      method: 'PUT',
      headers: AuthService.getAuthHeaders(),
      body: JSON.stringify(info),
    })
    return authenticatedResult<null>(response, 'changePassword')
  },

  // Feature 025: a resposta é neutra, exista ou não a conta. Nunca logar o email.
  forgotPassword: async (info: ForgotPasswordInfo): Promise<Result<null>> => {
    console.log('[AuthService] forgotPassword — POST /auth/password/forgot')
    const response = await fetch(`${getApiUrl()}/auth/password/forgot`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(info),
    })
    return parseResult<null>(response, 'forgotPassword')
  },

  // O token do link vai só no corpo; nunca em log nem na URL da chamada.
  resetPassword: async (info: ResetPasswordInfo): Promise<Result<null>> => {
    console.log('[AuthService] resetPassword — POST /auth/password/reset')
    const response = await fetch(`${getApiUrl()}/auth/password/reset`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(info),
    })
    return parseResult<null>(response, 'resetPassword')
  },

  // ---------- Feature 036: confirmação do e-mail (aceitam a conta pendente) ----------

  getEmailVerification: async (): Promise<EmailVerificationResult<EmailVerificationStatusInfo>> => {
    console.log('[AuthService] getEmailVerification — GET /auth/email-verification')
    const response = await fetch(`${getApiUrl()}/auth/email-verification`, { headers: AuthService.getAuthHeaders() })
    return verificationResult<EmailVerificationStatusInfo>(response, 'getEmailVerification')
  },

  // O código nunca vai para o log.
  confirmEmail: async (code: string): Promise<EmailVerificationResult<UserInfo, EmailVerificationFailureInfo>> => {
    console.log('[AuthService] confirmEmail — POST /auth/email-verification/confirm')
    const response = await fetch(`${getApiUrl()}/auth/email-verification/confirm`, {
      method: 'POST',
      headers: AuthService.getAuthHeaders(),
      body: JSON.stringify({ code }),
    })
    const result = await verificationResult<UserInfo, EmailVerificationFailureInfo>(response, 'confirmEmail')
    if (result.sucesso && result.dados) storeUser(result.dados)
    return result
  },

  resendEmailCode: async (): Promise<EmailVerificationResult<EmailVerificationSendInfo, EmailVerificationSendInfo>> => {
    console.log('[AuthService] resendEmailCode — POST /auth/email-verification/resend')
    const response = await fetch(`${getApiUrl()}/auth/email-verification/resend`, {
      method: 'POST',
      headers: AuthService.getAuthHeaders(),
    })
    return verificationResult<EmailVerificationSendInfo, EmailVerificationSendInfo>(response, 'resendEmailCode')
  },

  changePendingEmail: async (
    email: string,
  ): Promise<EmailVerificationResult<EmailVerificationChangeEmailResultInfo, EmailVerificationSendInfo>> => {
    console.log('[AuthService] changePendingEmail — PUT /auth/email-verification/email')
    const response = await fetch(`${getApiUrl()}/auth/email-verification/email`, {
      method: 'PUT',
      headers: AuthService.getAuthHeaders(),
      body: JSON.stringify({ email }),
    })
    const result = await verificationResult<EmailVerificationChangeEmailResultInfo, EmailVerificationSendInfo>(
      response,
      'changePendingEmail',
    )
    if (result.sucesso && result.dados?.user) storeUser(result.dados.user)
    return result
  },

  logout: () => {
    console.log('[AuthService] logout — removendo token e usuário')
    clearStorage()
  },

  getToken: (): string | null => {
    return localStorage.getItem(AUTH_STORAGE_KEY)
  },

  getUser: (): UserInfo | null => {
    const raw = localStorage.getItem(USER_STORAGE_KEY)
    if (!raw) return null
    try {
      return JSON.parse(raw) as UserInfo
    } catch {
      return null
    }
  },

  // Token vencido ou ilegivel conta como ausente: o painel volta ao login sem gastar uma chamada (US3).
  isAuthenticated: (): boolean => {
    const token = localStorage.getItem(AUTH_STORAGE_KEY)
    if (!token) return false

    const exp = readTokenExpiration(token)
    if (exp === null || exp * 1000 <= Date.now()) {
      console.warn('[AuthService] isAuthenticated — token expirado ou inválido, limpando')
      clearStorage()
      return false
    }
    return true
  },

  getAuthHeaders: (): HeadersInit => {
    const token = localStorage.getItem(AUTH_STORAGE_KEY)
    return {
      'Content-Type': 'application/json',
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    }
  },

  getAuthHeadersWithoutContentType: (): HeadersInit => {
    const token = localStorage.getItem(AUTH_STORAGE_KEY)
    return token ? { Authorization: `Bearer ${token}` } : {}
  },

  /**
   * Chamado pelo `handleResponse` de todos os services. 401: sessão vencida, volta ao login.
   * 403 com `codigo: "email_not_verified"` (feature 036): leva à confirmação do e-mail, guardando
   * a página atual em `?redirect=` (a leitura do corpo é feita numa cópia, sem consumir a resposta).
   */
  handleUnauthorized: (response: Response): boolean => {
    if (response.status === 401) {
      clearStorage()
      window.location.href = loginPath(true)
      return true
    }
    if (response.status === 403) checkEmailNotVerified(response)
    return false
  },
}
