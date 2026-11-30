import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

export const strongPasswordPattern = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,}$/;

export const passwordsMatch: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
  const password = control.get('password')?.value as string | undefined;
  const confirmPassword = control.get('confirmPassword')?.value as string | undefined;
  return !confirmPassword || password === confirmPassword ? null : { passwordMismatch: true };
};
