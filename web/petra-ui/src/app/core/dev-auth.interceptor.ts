import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { DevIdentityService } from './dev-identity.service';

export const devAuthInterceptor: HttpInterceptorFn = (req, next) => {
  const identity = inject(DevIdentityService).current(); // Sprint 5: the Entra ID token

  const authed = req.clone({
    setHeaders: {
      'X-Dev-User': identity.user,
      'X-Dev-Role': identity.role,
    },
  });
  return next(authed);
};
