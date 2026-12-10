namespace Claims.Domain;

/// <summary>Invalid input (maps to HTTP 400).</summary>
public class ClaimValidationException(string message) : Exception(message);

/// <summary>Action not allowed in the claim's current state or for this caller (maps to HTTP 409).</summary>
public class InvalidClaimTransitionException(string message) : Exception(message);

/// <summary>Entity does not exist or is not visible to the caller (maps to HTTP 404).</summary>
public class NotFoundException(string message) : Exception(message);
