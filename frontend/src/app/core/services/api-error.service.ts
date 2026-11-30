import { HttpErrorResponse } from '@angular/common/http';
import { ApiProblem } from '../models/auth.models';

export function readableApiError(error: unknown, fallback: string): string {
  if (!(error instanceof HttpErrorResponse)) return fallback;
  if (error.status === 0) return 'Can’t reach the server. Check that the API is running and try again.';
  if (error.status === 401) return 'Your email or password is incorrect. Please try again.';

  const body = error.error as ApiProblem | string | null;
  if (typeof body === 'string' && body.trim()) return body;
  if (body && typeof body === 'object') {
    const validation = body.errors ? Object.values(body.errors).flat().join(' ') : '';
    return validation || body.detail || body.message || body.title || fallback;
  }
  return error.status === 400 ? 'Please check your details and try again.' : fallback;
}
