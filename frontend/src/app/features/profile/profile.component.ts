import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { finalize } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { readableApiError } from '../../core/services/api-error.service';

@Component({
  selector: 'app-profile',
  standalone: true,
  imports: [DatePipe],
  template: `
    <main class="profile-page">
      <header class="profile-header">
        <a class="brand profile-brand" href="/profile"><span class="brand-mark">N</span> northstar</a>
        <div class="header-right"><span class="secure-label"><span class="status-dot"></span> SECURE PROFILE</span><button class="logout-button" type="button" (click)="logout()">Log out <span aria-hidden="true">↗</span></button></div>
      </header>

      <section class="profile-main">
        <div class="profile-intro"><span class="eyebrow">YOUR ACCOUNT</span><h1>Your space,<br><em>at a glance.</em></h1><p>Everything is in its place. Here are your account details.</p></div>

        @if (loading()) {
          <section class="profile-card loading-card" aria-label="Loading profile"><div class="loading-avatar"></div><div class="loading-lines"><span></span><span></span></div></section>
        } @else if (profile(); as user) {
          <section class="profile-card">
            <div class="profile-card-top"><div class="avatar-wrap">
              @if (user.avatarUrl) { <img class="avatar" [src]="user.avatarUrl" alt="Profile avatar"> }
              @else { <div class="avatar avatar-initials">{{ initials(user.displayName) }}</div> }
              <span class="online-indicator" aria-label="Account active"></span>
            </div><div class="account-status"><span class="status-dot"></span> ACTIVE ACCOUNT</div></div>
            <div class="profile-name"><h2>{{ user.displayName }}</h2><p>Welcome to your Northstar account</p></div>
            <div class="profile-divider"></div>
            <div class="detail-row"><span class="detail-icon">✳</span><div><small>ACCOUNT ID</small><p>{{ user.userId }}</p></div></div>
            <div class="detail-row"><span class="detail-icon">◷</span><div><small>MEMBER SINCE</small><p>{{ user.createdAt | date:'MMMM d, y' }}</p></div></div>
            <div class="profile-card-bottom"><span class="verified-icon">✓</span><span>Your profile is private and secure.</span><span class="bottom-spark">✳</span></div>
          </section>
        } @else {
          <section class="profile-card profile-error"><span class="eyebrow">COULDN’T LOAD YOUR PROFILE</span><p>{{ error() }}</p><button class="primary-button" type="button" (click)="loadProfile()">Try again <span class="button-arrow">→</span></button></section>
        }
        <div class="profile-note"><span>✦</span> A little more clarity, every day.</div>
      </section>
      <footer class="profile-footer"><span>© 2026 Northstar</span><span>MADE FOR FOCUS <b>✳</b></span></footer>
      <div class="profile-orb orb-one"></div><div class="profile-orb orb-two"></div>
    </main>
  `,
})
export class ProfileComponent implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  readonly profile = this.auth.profile;
  readonly loading = signal(true);
  readonly error = signal('');

  ngOnInit(): void { this.loadProfile(); }

  loadProfile(): void {
    this.loading.set(true);
    this.error.set('');
    this.auth.loadProfile().pipe(finalize(() => this.loading.set(false))).subscribe({
      error: (error: unknown) => this.error.set(readableApiError(error, 'Please check your connection and try again.')),
    });
  }

  initials(name: string): string {
    return name.split(/\s+/).filter(Boolean).slice(0, 2).map((part) => part[0]?.toUpperCase()).join('');
  }

  logout(): void {
    this.auth.logout();
    void this.router.navigate(['/login']);
  }
}
