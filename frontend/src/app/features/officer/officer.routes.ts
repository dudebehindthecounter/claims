import { Routes } from '@angular/router';
import { DashboardComponent } from './dashboard.component';
import { OfficerClaimDetailComponent } from './officer-claim-detail.component';
import { QueueComponent } from './queue.component';

export const OFFICER_ROUTES: Routes = [
  { path: '', component: QueueComponent },
  { path: 'dashboard', component: DashboardComponent },
  { path: 'claims/:id', component: OfficerClaimDetailComponent },
];
