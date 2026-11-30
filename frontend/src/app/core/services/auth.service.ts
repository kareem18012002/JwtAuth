import { computed, Injectable, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthResponse, LoginRequest, ProfileResponse, RegisterRequest } from '../models/auth.models';

const ACCESS_TOKEN_KEY = 'jwt-auth.access-token';
const REFRESH_TOKEN_KEY = 'jwt-auth.refresh-token';

@Injectable({ providedIn: 'root' })
export class AuthService {
  readonly profile = signal<ProfileResponse | null>(null);
  private readonly hasAccessToken = signal(Boolean(localStorage.getItem(ACCESS_TOKEN_KEY)));
  readonly isAuthenticated = computed(() => this.hasAccessToken());
  private readonly authUrl = `${environment.apiBaseUrl}/api/auth`;

  constructor(private readonly http: HttpClient) {}

  get accessToken(): string | null {
    return localStorage.getItem(ACCESS_TOKEN_KEY);
  }

  private get refreshToken(): string | null {
    return localStorage.getItem(REFRESH_TOKEN_KEY);
  }

  register(request: RegisterRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.authUrl}/register`, request).pipe(tap((response) => this.saveSession(response)));
  }

  login(request: LoginRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.authUrl}/login`, request).pipe(tap((response) => this.saveSession(response)));
  }

  googleLogin(idToken: string): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.authUrl}/google`, { idToken }).pipe(tap((response) => this.saveSession(response)));
  }

  loadProfile(): Observable<ProfileResponse> {
    return this.http.get<ProfileResponse>(`${this.authUrl}/me`).pipe(tap((profile) => this.profile.set(profile)));
  }

  refreshSession(): Observable<AuthResponse> {
    const refreshToken = this.refreshToken;
    if (!refreshToken) throw new Error('No refresh token is available.');
    return this.http.post<AuthResponse>(`${this.authUrl}/refresh-token`, { refreshToken }).pipe(tap((response) => this.saveSession(response)));
  }

  logout(): void {
    const refreshToken = this.refreshToken;
    if (refreshToken) {
      this.http.post<void>(`${this.authUrl}/logout`, { refreshToken }).subscribe({ error: () => undefined });
    }
    localStorage.removeItem(ACCESS_TOKEN_KEY);
    localStorage.removeItem(REFRESH_TOKEN_KEY);
    this.hasAccessToken.set(false);
    this.profile.set(null);
  }

  private saveSession(response: AuthResponse): void {
    localStorage.setItem(ACCESS_TOKEN_KEY, response.accessToken);
    localStorage.setItem(REFRESH_TOKEN_KEY, response.refreshToken);
    this.hasAccessToken.set(true);
  }
}
