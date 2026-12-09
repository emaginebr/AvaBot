export interface AuthCredentials {
  email: string;
  password: string;
}

export interface RegisterInfo {
  name: string;
  email: string;
  password: string;
}

export interface UserInfo {
  userId: number;
  name: string;
  email: string;
  createdAt: string;
  /** Feature 036: false enquanto o e-mail não foi confirmado com o código de 6 dígitos. */
  emailVerified: boolean;
}

export interface AuthResultInfo {
  token: string;
  expiresAt: string;
  user: UserInfo;
}

export interface PasswordChangeInfo {
  currentPassword: string;
  newPassword: string;
}

/** Pedido de recuperação de senha (feature 025). A resposta é sempre a mesma, exista ou não a conta. */
export interface ForgotPasswordInfo {
  email: string;
}

/** Senha nova com o token do link de recuperação (feature 025). */
export interface ResetPasswordInfo {
  token: string;
  newPassword: string;
}

// ---------- Feature 036: confirmação do e-mail ----------

/** `GET auth/email-verification`. Datas em ISO 8601; nulas quando não se aplicam. */
export interface EmailVerificationStatusInfo {
  email: string;
  emailVerified: boolean;
  /** Quando o reenvio fica disponível. Nulo = disponível agora. */
  resendAvailableAt: string | null;
  /** Validade do código vigente. Nulo = não há código vigente. */
  expiresAt: string | null;
}

/** `POST auth/email-verification/resend` (200) e `dados` do 429. */
export interface EmailVerificationSendInfo {
  resendAvailableAt: string;
  expiresAt: string | null;
}

/** `PUT auth/email-verification/email` (200). */
export interface EmailVerificationChangeEmailResultInfo {
  user: UserInfo;
  resendAvailableAt: string;
  expiresAt: string | null;
}

/** `dados` do 400 de código errado, vencido ou invalidado. */
export interface EmailVerificationFailureInfo {
  attemptsLeft: number;
  requiresNewCode: boolean;
}

/**
 * Resultado das chamadas da confirmação: mantém o `status` HTTP e o `dados` também nos erros
 * (400 com tentativas restantes, 429 com a hora do próximo reenvio, 409 da conta já confirmada).
 */
export interface EmailVerificationResult<T, F = unknown> {
  sucesso: boolean;
  status: number;
  mensagem: string;
  erros: string[];
  dados: T | null;
  /** `dados` da resposta de erro, quando houver. */
  falha: F | null;
}
