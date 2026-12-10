using UserManagementAPI.Models;

namespace UserManagementAPI.Data;

/// <summary>
/// In-memory user repository. Registered as a singleton so state survives across
/// requests for the lifetime of the process.
///
/// <para>Data lives in a <see cref="Dictionary{TKey,TValue}"/> keyed by id for
/// O(1) lookups/updates/deletes, and a secondary <see cref="HashSet{T}"/> of
/// emails gives O(1) uniqueness checks (case-insensitive) instead of scanning
/// every user. A lock keeps it safe for concurrent requests; a real deployment
/// would swap this for a database with the same contracts.</para>
/// </summary>
public class UserStore
{
    private readonly Dictionary<int, User> _users = [];
    private readonly HashSet<string> _emails = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();
    private int _nextId = 1;

    public UserStore()
    {
        // A couple of seed records so the API is testable the moment it starts.
        Add(new CreateUserRequest("Ada", "Lovelace", "ada.lovelace@techhive.com", "IT"));
        Add(new CreateUserRequest("Alan", "Turing", "alan.turing@techhive.com", "HR"));
    }

    public IReadOnlyList<User> GetAll()
    {
        lock (_gate)
        {
            // Ordered by id so callers get a stable, predictable list.
            return _users.Values
                .OrderBy(u => u.Id)
                .Select(Clone)
                .ToList();
        }
    }

    public bool Exists(int id)
    {
        lock (_gate)
        {
            return _users.ContainsKey(id);
        }
    }

    public User? GetById(int id)
    {
        lock (_gate)
        {
            return _users.TryGetValue(id, out var user) ? Clone(user) : null;
        }
    }

    /// <summary>
    /// True when another user already owns this email. Comparison is
    /// case-insensitive and O(1) via the email index; pass
    /// <paramref name="excludeUserId"/> on update so a user can keep its own email.
    /// </summary>
    public bool EmailExists(string email, int? excludeUserId = null)
    {
        lock (_gate)
        {
            if (!_emails.Contains(email))
            {
                return false;
            }

            // The email belongs to someone; it is not a conflict if that someone
            // is the very user being updated.
            if (excludeUserId is int skipId
                && _users.TryGetValue(skipId, out var skipUser)
                && string.Equals(skipUser.Email, email, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }
    }

    public User Add(CreateUserRequest request)
    {
        lock (_gate)
        {
            var user = new User
            {
                Id = _nextId++,
                FirstName = Safe(request.FirstName),
                LastName = Safe(request.LastName),
                Email = Safe(request.Email),
                Department = Safe(request.Department),
                CreatedAt = DateTime.UtcNow
            };

            _users.Add(user.Id, user);
            _emails.Add(user.Email);
            return Clone(user);
        }
    }

    public User? Update(int id, UpdateUserRequest request)
    {
        lock (_gate)
        {
            if (!_users.TryGetValue(id, out var user))
            {
                return null;
            }

            var newEmail = Safe(request.Email);
            if (!string.Equals(user.Email, newEmail, StringComparison.OrdinalIgnoreCase))
            {
                // Keep the email index in sync when the email actually changes.
                _emails.Remove(user.Email);
                _emails.Add(newEmail);
            }

            user.FirstName = Safe(request.FirstName);
            user.LastName = Safe(request.LastName);
            user.Email = newEmail;
            user.Department = Safe(request.Department);
            return Clone(user);
        }
    }

    public bool Delete(int id)
    {
        lock (_gate)
        {
            if (!_users.Remove(id, out var removed))
            {
                return false;
            }

            _emails.Remove(removed.Email);
            return true;
        }
    }

    // Null-tolerant trim: validation should catch nulls first, but this is the
    // last line of defense so a null field can never crash the store.
    private static string Safe(string? value) => (value ?? string.Empty).Trim();

    // Callers always receive a copy, so they can never mutate the stored state.
    private static User Clone(User user) => new()
    {
        Id = user.Id,
        FirstName = user.FirstName,
        LastName = user.LastName,
        Email = user.Email,
        Department = user.Department,
        CreatedAt = user.CreatedAt
    };
}
