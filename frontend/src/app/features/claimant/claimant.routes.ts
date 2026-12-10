import { Routes } from '@angular/router';
import { ClaimsListComponent } from './claims-list.component';
import { NewClaimComponent } from './new-claim.component';
import { ClaimDetailComponent } from './claim-detail.component';

export const CLAIMANT_ROUTES: Routes = [
  { path: '', component: ClaimsListComponent },
  { path: 'new', component: NewClaimComponent },
  { path: ':id', component: ClaimDetailComponent },
];
