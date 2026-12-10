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
export type DocumentDto = Schemas['DocumentDto'];
export type InformationRequest = Schemas['InformationRequestDto'];
export type TimelineEntry = Schemas['TimelineEntryDto'];
export type ClaimType = Schemas['ClaimType'];
export type ClaimStatus = Schemas['ClaimStatus'];
export type ClaimPriority = Schemas['ClaimPriority'];
export type Market = Schemas['Market'];
export type PropertyDamageType = Schemas['PropertyDamageType'];
