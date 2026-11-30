import { AfterViewInit, Component, ElementRef, ViewChild, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { readableApiError } from '../../../core/services/api-error.service';
import { renderGoogleButton } from '../google-identity';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <main class="auth-layout">
      <section class="brand-panel">
        <a class="brand" routerLink="/login" aria-label="Northstar home"><span class="brand-mark">N</span> northstar</a>
        <div class="brand-copy">
          <span class="eyebrow">YOUR SPACE, SECURED</span>
          <h1>Good to<br>have you<br><em>back.</em></h1>
          <p>Pick up right where you left off. Your workspace is waiting.</p>
        </div>
        <div class="panel-foot"><span class="status-dot"></span> Your account is protected with secure sign-in</div>
        <div class="orb orb-one"></div><div class="orb orb-two"></div>
      </section>

      <section class="form-panel">
        <div class="mobile-brand"><span class="brand-mark">N</span> northstar</div>
        <div class="form-wrap">
          <div class="form-heading"><span class="eyebrow">WELCOME BACK</span><h2>Sign in to your account</h2><p>Enter your details below to continue.</p></div>
          <div #googleButton class="google-button"></div>
          <div class="divider"><span></span><small>or continue with email</small><span></span></div>

          <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
            <label class="field"><span>Email address</span><input type="email" formControlName="email" placeholder="you@example.com" autocomplete="email" [class.invalid]="showError('email')"><small class="field-error" [hidden]="!showError('email')">{{ emailError() }}</small></label>
            <label class="field"><span>Password</span><input type="password" formControlName="password" placeholder="Enter your password" autocomplete="current-password" [class.invalid]="showError('password')"><small class="field-error" [hidden]="!showError('password')">{{ passwordError() }}</small></label>
            <div class="form-error" [hidden]="!error()">{{ error() }}</div>
            <button class="primary-button" type="submit" [disabled]="loading()"><span>{{ loading() ? 'Signing in…' : 'Sign in' }}</span><span class="button-arrow" aria-hidden="true">→</span></button>
          </form>
          <p class="switch-copy">New to Northstar? <a routerLink="/register">Create an account</a></p>
          <p class="legal-copy">By continuing, you agree to our <a href="#terms">Terms of Service</a> and <a href="#privacy">Privacy Policy</a>.</p>
        </div>
        <div class="form-bottom"><span>© 2026 Northstar</span><a href="mailto:support@example.com">Need help?</a></div>
      </section>
    </main>
  `,
})
export class LoginComponent implements AfterViewInit {
  @ViewChild('googleButton', { static: true }) private googleButton!: ElementRef<HTMLElement>;
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required]],
  });

  ngAfterViewInit(): void {
    renderGoogleButton(this.googleButton.nativeElement, 'signin_with', (credential) => this.signInWithGoogle(credential));
  }

  showError(field: 'email' | 'password'): boolean {
    const control = this.form.controls[field];
    return control.invalid && (control.touched || this.form.dirty);
  }

  emailError(): string {
    const control = this.form.controls.email;
    return control.hasError('required') ? 'Enter your email address.' : 'Enter a valid email address.';
  }

  passwordError(): string { return 'Enter your password.'; }

  submit(): void {
    this.form.markAllAsTouched();
    this.error.set('');
    if (this.form.invalid) return;
    this.loading.set(true);
    this.auth.login(this.form.getRawValue()).pipe(finalize(() => this.loading.set(false))).subscribe({
      next: () => void this.router.navigate(['/profile']),
      error: (error: unknown) => this.error.set(readableApiError(error, 'We couldn’t sign you in. Please try again.')),
    });
  }

  private signInWithGoogle(idToken: string): void {
    this.error.set('');
    this.loading.set(true);
    this.auth.googleLogin(idToken).pipe(finalize(() => this.loading.set(false))).subscribe({
      next: () => void this.router.navigate(['/profile']),
      error: (error: unknown) => this.error.set(readableApiError(error, 'Google sign-in failed. Please try again.')),
    });
  }
}
