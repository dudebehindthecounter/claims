import { Routes } from '@angular/router';
import { DashboardComponent } from './dashboard.component';
import { OfficerClaimDetailComponent } from './officer-claim-detail.component';
import { QueueComponent } from './queue.component';

export const OFFICER_ROUTES: Routes = [
  { path: '', title: 'Claims queue', component: QueueComponent },
  { path: 'dashboard', title: 'Dashboard', component: DashboardComponent },
  { path: 'claims/:id', title: 'Claim details', component: OfficerClaimDetailComponent },
];
