import { AfterViewInit, Component, ElementRef, ViewChild, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { readableApiError } from '../../../core/services/api-error.service';
import { passwordsMatch, strongPasswordPattern } from '../auth-form.validators';
import { renderGoogleButton } from '../google-identity';

@Component({
  selector: 'app-register',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <main class="auth-layout">
      <section class="brand-panel brand-panel-register">
        <a class="brand" routerLink="/register" aria-label="Northstar home"><span class="brand-mark">N</span> northstar</a>
        <div class="brand-copy">
          <span class="eyebrow">A BETTER WAY TO BEGIN</span>
          <h1>Make room<br>for what<br><em>matters.</em></h1>
          <p>One account, a calmer place to organize your work and ideas.</p>
        </div>
        <div class="brand-stat"><span class="stat-number">01</span><span>Everything you need,<br>right where you need it.</span><span class="stat-line"></span></div>
        <div class="orb orb-one"></div><div class="orb orb-two"></div>
      </section>

      <section class="form-panel">
        <div class="mobile-brand"><span class="brand-mark">N</span> northstar</div>
        <div class="form-wrap form-wrap-register">
          <div class="form-heading"><span class="eyebrow">GET STARTED — IT’S FREE</span><h2>Create your account</h2><p>Set up your account in just a few steps.</p></div>
          <div #googleButton class="google-button"></div>
          <div class="divider"><span></span><small>or sign up with email</small><span></span></div>

          <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
            <label class="field"><span>Full name</span><input type="text" formControlName="fullName" placeholder="e.g. Alex Morgan" autocomplete="name" [class.invalid]="showError('fullName')"><small class="field-error" [hidden]="!showError('fullName')">{{ fullNameError() }}</small></label>
            <label class="field"><span>Email address</span><input type="email" formControlName="email" placeholder="you@example.com" autocomplete="email" [class.invalid]="showError('email')"><small class="field-error" [hidden]="!showError('email')">{{ emailError() }}</small></label>
            <div class="field-grid">
              <label class="field"><span>Password</span><input type="password" formControlName="password" placeholder="Create a password" autocomplete="new-password" [class.invalid]="showError('password')"><small class="field-error" [hidden]="!showError('password')">{{ passwordError() }}</small></label>
              <label class="field"><span>Confirm password</span><input type="password" formControlName="confirmPassword" placeholder="Repeat password" autocomplete="new-password" [class.invalid]="showError('confirmPassword')"><small class="field-error" [hidden]="!showError('confirmPassword')">{{ confirmPasswordError() }}</small></label>
            </div>
            <p class="password-hint">Use at least 8 characters, including uppercase, lowercase, and a number.</p>
            <div class="form-error" [hidden]="!error()">{{ error() }}</div>
            <button class="primary-button" type="submit" [disabled]="loading()"><span>{{ loading() ? 'Creating account…' : 'Create account' }}</span><span class="button-arrow" aria-hidden="true">→</span></button>
          </form>
          <p class="switch-copy">Already have an account? <a routerLink="/login">Sign in</a></p>
          <p class="legal-copy">By creating an account, you agree to our <a href="#terms">Terms</a> and <a href="#privacy">Privacy Policy</a>.</p>
        </div>
        <div class="form-bottom"><span>© 2026 Northstar</span><a href="mailto:support@example.com">Need help?</a></div>
      </section>
    </main>
  `,
})
export class RegisterComponent implements AfterViewInit {
  @ViewChild('googleButton', { static: true }) private googleButton!: ElementRef<HTMLElement>;
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly form = this.fb.nonNullable.group({
    fullName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(100)]],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.pattern(strongPasswordPattern)]],
    confirmPassword: ['', [Validators.required]],
  }, { validators: passwordsMatch });

  ngAfterViewInit(): void {
    renderGoogleButton(this.googleButton.nativeElement, 'signup_with', (credential) => this.signInWithGoogle(credential));
  }

  showError(field: 'fullName' | 'email' | 'password' | 'confirmPassword'): boolean {
    const control = this.form.controls[field];
    return (control.invalid || (field === 'confirmPassword' && this.form.hasError('passwordMismatch')))
      && (control.touched || this.form.dirty);
  }

  fullNameError(): string {
    const control = this.form.controls.fullName;
    if (control.hasError('required')) return 'Enter your full name.';
    return 'Your name must be at least 2 characters.';
  }

  emailError(): string {
    const control = this.form.controls.email;
    return control.hasError('required') ? 'Enter your email address.' : 'Enter a valid email address.';
  }

  passwordError(): string {
    return this.form.controls.password.hasError('required')
      ? 'Create a password.'
      : 'Use 8+ characters with uppercase, lowercase, and a number.';
  }

  confirmPasswordError(): string {
    return this.form.controls.confirmPassword.hasError('required') ? 'Confirm your password.' : 'Passwords do not match.';
  }

  submit(): void {
    this.form.markAllAsTouched();
    this.error.set('');
    if (this.form.invalid) return;
    this.loading.set(true);
    this.auth.register(this.form.getRawValue()).pipe(finalize(() => this.loading.set(false))).subscribe({
      next: () => void this.router.navigate(['/profile']),
      error: (error: unknown) => this.error.set(readableApiError(error, 'We couldn’t create your account. Please try again.')),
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
