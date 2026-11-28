import { inject } from '@angular/core';
import { CanActivateChildFn, Router } from '@angular/router';
import { AdminAuthService } from '../services/admin-auth.service';

/** The CRM pages a CRM agent may open (the API also limits them to their own customers). */
const AGENT_PAGES = [
  /^\/admin\/crm\/customers(?!\/import)(\/|\?|$)/,
  /^\/admin\/crm\/bookings\/new(\?|$)/,
  /^\/admin\/crm\/follow-ups(\/|\?|$)/,
  /^\/admin\/crm\/pipeline(\/|\?|$)/,
  /^\/admin\/crm\/communications(\/|\?|$)/,
];

/** Inside /admin: CRM agents stay on their CRM pages; any other admin page sends them to their customers. */
export const adminAreaGuard: CanActivateChildFn = (_route, state) => {
  const auth = inject(AdminAuthService);
  if (!auth.isCrmAgent()) return true;
  return AGENT_PAGES.some((page) => page.test(state.url)) ? true : inject(Router).createUrlTree(['/admin/crm/customers']);
};
