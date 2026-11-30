export interface AuthResponse {
  userId: string;
  displayName: string;
  avatarUrl: string | null;
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
}

export interface ProfileResponse {
  userId: string;
  displayName: string;
  avatarUrl: string | null;
  createdAt: string;
}

export interface RegisterRequest {
  fullName: string;
  email: string;
  password: string;
  confirmPassword: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface ApiProblem {
  title?: string;
  detail?: string;
  message?: string;
  errors?: Record<string, string[] | string>;
}
