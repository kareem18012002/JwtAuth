export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  expiresAtUtc: string;
  user: UserResponse;
}

export interface UserResponse {
  id: string;
  fullName: string;
  email: string;
}

export type ProfileResponse = UserResponse;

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
