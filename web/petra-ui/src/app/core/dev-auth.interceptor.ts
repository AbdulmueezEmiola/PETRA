import { HttpInterceptorFn } from '@angular/common/http';

export const devAuthInterceptor: HttpInterceptorFn = (req, next) => {
  const user = 'abdul'; // Sprint 4: the dev user; Sprint 5: the Entra ID token
  const role = 'Operator'; // Sprint 4: the dev role; Sprint 5: the token's role claim

  const authed = req.clone({
    setHeaders: {
      'X-Dev-User': user,
      'X-Dev-Role': role,
    },
  });
  return next(authed);
};
