import type { components } from './schema';

type Schemas = components['schemas'];

export type ClaimDetail = Schemas['ClaimDetailDto'];
export type ClaimSummary = Schemas['ClaimSummaryDto'];
export type SubmitClaimRequest = Schemas['SubmitClaimRequest'];
export type PagedClaims = Schemas['PagedResultOfClaimSummaryDto'];
export type MyWorkload = Schemas['MyWorkloadDto'];
export type TeamWorkload = Schemas['TeamWorkloadDto'];
export type LiabilitySummary = Schemas['LiabilitySummaryDto'];
export type AppNotification = Schemas['NotificationDto'];
export type AuthUser = Schemas['UserDto'];
export type LoginResponse = Schemas['LoginResponse'];
export type UserRole = Schemas['UserRole'];
