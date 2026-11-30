import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const token = auth.accessToken;
  const authorized = token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;

  return next(authorized).pipe(
    catchError((error: unknown) => {
      const isUnauthorized = error instanceof HttpErrorResponse && error.status === 401;
      const isRefreshRequest = request.url.endsWith('/refresh-token');
      const hasRefreshToken = Boolean(localStorage.getItem('jwt-auth.refresh-token'));
      if (!isUnauthorized || isRefreshRequest || !token) return throwError(() => error);
      if (!hasRefreshToken) {
        auth.logout();
        void router.navigate(['/login']);
        return throwError(() => error);
      }

      return auth.refreshSession().pipe(
        switchMap((session) => next(request.clone({ setHeaders: { Authorization: `Bearer ${session.accessToken}` } }))),
        catchError((refreshError: unknown) => {
          auth.logout();
          void router.navigate(['/login']);
          return throwError(() => refreshError);
        }),
      );
    }),
  );
};
