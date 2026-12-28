using BusinessLogic.Enums;
using BusinessLogic.Records;

namespace BusinessLogic.Interfaces;

public interface IUserAdministration
{
    Task<IReadOnlyList<ManagedUser>> ListAsync();
    Task<UserCreationResult> CreateAsync(string email, string password, bool isAdmin);
}

