import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AdminRole, AdminUser, AdminUserService } from '../../../core/services/admin-user.service';
import { AdminAuthService } from '../../../core/services/admin-auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { StatePanelComponent } from '../../../shared/components/state-panel.component';

type LoadState = 'loading' | 'ready' | 'error';

const errorText = (err: HttpErrorResponse, fallback: string): string =>
  err?.error?.errors?.[0] ?? err?.error?.message ?? fallback;

/**
 * Admin → Team: who can sign in at /admin. A CRM agent only gets Admin → CRM, sees only the customers
 * assigned to them (assign customers from the CRM customer form), and books from a customer's CRM page.
 */
@Component({
  selector: 'app-team',
  standalone: true,
  imports: [CommonModule, FormsModule, StatePanelComponent],
  styles: `
    .tm-role { display: inline-flex; padding: 3px 10px; border-radius: 999px; font-size: 11.5px; font-weight: 600; }
    .tm-role.admin { background: var(--accent-soft); color: var(--accent); }
    .tm-role.agent { background: var(--info-bg); color: var(--info); }
    .tm-actions { display: flex; flex-wrap: wrap; gap: 6px; justify-content: flex-end; }
    .tm-form { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 10px; align-items: end; }
    .tm-help { margin: 8px 0 0; font-size: 12px; color: var(--muted); line-height: 1.5; }
    @media (max-width: 900px) { .tm-form { grid-template-columns: 1fr 1fr; } }
    @media (max-width: 520px) { .tm-form { grid-template-columns: 1fr; } }
  `,
  template: `
    <div class="ahead">
      <div>
        <h2>Team</h2>
        <div class="sub">People who can sign in to the admin — admins see everything, CRM agents only their own CRM customers</div>
      </div>
    </div>

    <div class="formsec">
      <h4>Add a person</h4>
      <div class="tm-form">
        <label class="fld" style="margin:0"><span class="lbl">Username</span><input class="inp" maxlength="100" autocomplete="off" [(ngModel)]="newUsername" /></label>
        <label class="fld" style="margin:0"><span class="lbl">Email</span><input class="inp" type="email" maxlength="200" [(ngModel)]="newEmail" /></label>
        <label class="fld" style="margin:0"><span class="lbl">Password (8+ characters)</span><input class="inp" type="password" autocomplete="new-password" [(ngModel)]="newPassword" /></label>
        <label class="fld" style="margin:0">
          <span class="lbl">Role</span>
          <select class="inp" [(ngModel)]="newRole">
            <option value="CrmAgent">CRM agent</option>
            <option value="Admin">Admin</option>
          </select>
        </label>
      </div>
      <p class="tm-help">
        A <b>CRM agent</b> only sees Admin → CRM: their assigned customers, follow-ups, pipeline and messages, and can
        create bookings from a customer's CRM page. They can't open bookings, trips, payments, reports or settings.
        Assign customers to them from the CRM customer form ("Assigned to").
      </p>
      @if (createError()) { <div class="errorbox" style="margin-top:10px">{{ createError() }}</div> }
      <button type="button" class="btn sm" style="margin-top:12px" [disabled]="creating()" (click)="create()">{{ creating() ? 'Adding…' : 'Add person' }}</button>
    </div>

    @switch (state()) {
      @case ('loading') { <app-state-panel kind="loading"></app-state-panel> }
      @case ('error') { <app-state-panel kind="error" message="Could not load the team."></app-state-panel> }
      @case ('ready') {
        <div class="panel" style="padding:16px">
          <div class="tblwrap">
            <table class="tbl">
              <tr><th>Person</th><th>Role</th><th>Customers</th><th>Last sign-in</th><th>Status</th><th></th></tr>
              @for (u of users(); track u.adminUserId) {
                <tr>
                  <td><b>{{ u.username }}</b>@if (u.adminUserId === meId) { <span class="note"> (you)</span> }<div class="note">{{ u.email }}</div></td>
                  <td>
                    <select class="inp" style="min-width:130px" [ngModel]="u.role" (ngModelChange)="changeRole(u, $event)" [disabled]="u.adminUserId === meId || busy() === u.adminUserId">
                      <option value="Admin">Admin</option>
                      <option value="CrmAgent">CRM agent</option>
                    </select>
                  </td>
                  <td>{{ u.assignedCustomers }}</td>
                  <td class="note">{{ u.lastLoginAt ? (u.lastLoginAt | date:'d MMM y, h:mm a') : 'Never' }}</td>
                  <td>@if (u.isDisabled) { <span class="badge bad">Disabled</span> } @else { <span class="badge ok">Active</span> }</td>
                  <td>
                    <div class="tm-actions">
                      <button type="button" class="btn sm ghost" [disabled]="busy() === u.adminUserId" (click)="resetPassword(u)">Reset password</button>
                      @if (u.adminUserId !== meId) {
                        <button type="button" class="btn sm ghost" [disabled]="busy() === u.adminUserId" (click)="toggleDisabled(u)">{{ u.isDisabled ? 'Enable' : 'Disable' }}</button>
                      }
                    </div>
                  </td>
                </tr>
              }
            </table>
          </div>
        </div>
      }
    }
  `,
})
export class TeamComponent implements OnInit {
  private readonly usersApi = inject(AdminUserService);
  private readonly toast = inject(ToastService);
  readonly meId = inject(AdminAuthService).currentAdmin()?.adminUserId ?? 0;

  readonly state = signal<LoadState>('loading');
  readonly users = signal<AdminUser[]>([]);
  readonly busy = signal<number | null>(null);
  readonly creating = signal(false);
  readonly createError = signal<string | null>(null);

  newUsername = '';
  newEmail = '';
  newPassword = '';
  newRole: AdminRole = 'CrmAgent';

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.usersApi.getUsers().subscribe({
      next: (u) => {
        this.users.set(u);
        this.state.set('ready');
      },
      error: () => this.state.set('error'),
    });
  }

  create(): void {
    this.createError.set(null);
    if (!this.newUsername.trim() || !this.newEmail.trim() || this.newPassword.length < 8) {
      this.createError.set('Enter a username, an email and a password of at least 8 characters.');
      return;
    }
    this.creating.set(true);
    this.usersApi.create({ username: this.newUsername.trim(), email: this.newEmail.trim(), password: this.newPassword, role: this.newRole }).subscribe({
      next: () => {
        this.creating.set(false);
        this.toast.success(`${this.newUsername.trim()} can now sign in at /admin.`);
        this.newUsername = '';
        this.newEmail = '';
        this.newPassword = '';
        this.load();
      },
      error: (err: HttpErrorResponse) => {
        this.creating.set(false);
        this.createError.set(errorText(err, 'Could not add this person.'));
      },
    });
  }

  changeRole(u: AdminUser, role: AdminRole): void {
    this.save(u, { email: u.email, role, isDisabled: u.isDisabled }, role === 'CrmAgent' ? `${u.username} is now a CRM agent.` : `${u.username} is now an admin.`);
  }

  toggleDisabled(u: AdminUser): void {
    if (!u.isDisabled && !confirm(`Disable ${u.username}? They're signed out and can't sign in until you enable them again.`)) return;
    this.save(u, { email: u.email, role: u.role, isDisabled: !u.isDisabled }, u.isDisabled ? `${u.username} enabled.` : `${u.username} disabled.`);
  }

  resetPassword(u: AdminUser): void {
    const password = prompt(`New password for ${u.username} (at least 8 characters):`);
    if (password === null) return;
    if (password.length < 8) {
      this.toast.error('The password must be at least 8 characters.');
      return;
    }
    this.busy.set(u.adminUserId);
    this.usersApi.resetPassword(u.adminUserId, password).subscribe({
      next: () => {
        this.busy.set(null);
        this.toast.success(`Password changed for ${u.username}.`);
      },
      error: (err: HttpErrorResponse) => {
        this.busy.set(null);
        this.toast.error(errorText(err, 'Could not change the password.'));
      },
    });
  }

  private save(u: AdminUser, request: { email: string; role: AdminRole; isDisabled: boolean }, done: string): void {
    this.busy.set(u.adminUserId);
    this.usersApi.update(u.adminUserId, request).subscribe({
      next: () => {
        this.busy.set(null);
        this.toast.success(done);
        this.load();
      },
      error: (err: HttpErrorResponse) => {
        this.busy.set(null);
        this.toast.error(errorText(err, 'Could not update this person.'));
        this.load();
      },
    });
  }
}
