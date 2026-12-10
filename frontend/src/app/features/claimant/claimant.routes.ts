import { Routes } from '@angular/router';
import { ClaimsListComponent } from './claims-list.component';
import { NewClaimComponent } from './new-claim.component';
import { ClaimDetailComponent } from './claim-detail.component';

export const CLAIMANT_ROUTES: Routes = [
  { path: '', title: 'My claims', component: ClaimsListComponent },
  { path: 'new', title: 'New claim', component: NewClaimComponent },
  { path: ':id', title: 'Claim details', component: ClaimDetailComponent },
];
