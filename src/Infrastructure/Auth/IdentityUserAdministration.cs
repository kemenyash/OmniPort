using BusinessLogic.Interfaces;
using BusinessLogic.Enums;
using BusinessLogic.Records;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Auth;

public sealed class IdentityUserAdministration : IUserAdministration
{
    private readonly UserManager<AppUser> userManager;
    private readonly ILogger<IdentityUserAdministration> logger;

    public IdentityUserAdministration(UserManager<AppUser> userManager, ILogger<IdentityUserAdministration> logger)
    {
        this.userManager = userManager;
        this.logger = logger;
    }
    public async Task<IReadOnlyList<ManagedUser>> ListAsync()
    {
        var users = await userManager.Users.OrderBy(user => user.Email).ToListAsync();
        var result = new List<ManagedUser>(users.Count);
        foreach (var user in users)
        {
            result.Add(new(user.Email ?? "", user.UserName ?? "", await userManager.IsInRoleAsync(user, "Admin")));
        }

        return result;
    }

    public async Task<UserCreationResult> CreateAsync(string email, string password, bool isAdmin)
    {
        var user = new AppUser { Email = email.Trim(), UserName = email.Trim(), EmailConfirmed = true };
        if (!(await userManager.CreateAsync(user, password)).Succeeded)
        {
            return UserCreationResult.Rejected;
        }

        if (!isAdmin || (await userManager.AddToRoleAsync(user, "Admin")).Succeeded)
        {
            return UserCreationResult.Created;
        }

        if (!(await userManager.DeleteAsync(user)).Succeeded)
        {
            logger.LogError("Could not roll back account {UserId} after role assignment failed", user.Id);
        }

        return UserCreationResult.RoleAssignmentFailed;
    }
}
