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
