namespace Claims.Domain;

public enum ClaimType { Motor, Property }
public enum Market { UK, IE, FR, DE, ES, NL }
public enum ClaimStatus { Submitted, UnderReview, InformationRequested, Settled, Rejected }
public enum ClaimPriority { Unassessed, Normal, High }
public enum UserRole { Claimant, ClaimsOfficer }
public enum PropertyDamageType { Fire, Flood, Theft, Storm, Other }

public record MotorDetails(string VehicleRegistration, bool ThirdPartyInvolved);
public record PropertyDetails(string PropertyAddress, PropertyDamageType DamageType);
