using Fincheck.Domain.Common;
using Fincheck.Domain.Errors;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;

namespace Fincheck.Domain.Entities;

public sealed class Category : Entity
{
    private Category(
        CategoryId id,
        TenantId tenantId,
        string name,
        CategoryId? parentId,
        string? color)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        ParentId = parentId;
        Color = color;
    }

    public CategoryId Id { get; }
    public TenantId TenantId { get; }
    public string Name { get; private set; }
    public CategoryId? ParentId { get; private set; }
    public string? Color { get; private set; }

    public static Result<Category> Create(
        TenantId tenantId,
        string name,
        CategoryId? parentId = null,
        string? color = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            return DomainErrors.Category.NameRequired;

        return new Category(
            CategoryId.New(),
            tenantId,
            name.Trim(),
            parentId,
            color);
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Category name is required.", nameof(name));

        Name = name.Trim();
    }

    public void SetParent(CategoryId? parentId) => ParentId = parentId;

    public void SetColor(string? color) => Color = color;

    internal static Category Rehydrate(
        CategoryId id,
        TenantId tenantId,
        string name,
        CategoryId? parentId,
        string? color) =>
        new(id, tenantId, name, parentId, color);
}
