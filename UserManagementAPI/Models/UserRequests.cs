namespace UserManagementAPI.Models;

/// <summary>
/// Payload accepted when creating a user. The server owns the Id and CreatedAt,
/// so they are intentionally excluded from the request contract.
/// </summary>
public record CreateUserRequest(
    string FirstName,
    string LastName,
    string Email,
    string Department);

/// <summary>
/// Payload accepted when updating a user. Same fields as creation; the Id stays
/// in the route so the body cannot be used to move a user to a different Id.
/// </summary>
public record UpdateUserRequest(
    string FirstName,
    string LastName,
    string Email,
    string Department);
