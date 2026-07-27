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

    public bool IsRoot => ParentId is null;

    public static Result<Category> Create(
        TenantId tenantId,
        string name,
        string? color = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            return DomainErrors.Category.NameRequired;

        // Always create as root; use AssignParent to attach under a validated parent.
        return new Category(
            CategoryId.New(),
            tenantId,
            name.Trim(),
            parentId: null,
            color);
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Category name is required.", nameof(name));

        Name = name.Trim();
    }

    /// <summary>
    /// Assigns a parent category. Hierarchy is limited to one level (root → child).
    /// Pass <paramref name="hasChildren"/> when this category already has subcategories;
    /// nesting a non-root under another parent would exceed max depth.
    /// </summary>
    public Result AssignParent(Category? parent, bool hasChildren = false)
    {
        if (parent is null)
        {
            ParentId = null;
            return Result.Success();
        }

        if (parent.Id == Id)
            return DomainErrors.Category.SelfParent;

        // Proposed parent is a direct child of this category → cycle.
        if (parent.ParentId == Id)
            return DomainErrors.Category.CircularParent;

        if (parent.ParentId is not null)
            return DomainErrors.Category.ParentMustBeRoot;

        if (hasChildren)
            return DomainErrors.Category.MaxDepthExceeded;

        ParentId = parent.Id;
        return Result.Success();
    }

    public void SetColor(string? color) => Color = color;

    internal static Category Rehydrate(
        CategoryId id,
        TenantId tenantId,
        string name,
        CategoryId? parentId,
        string? color) =>
        new(id, tenantId, name, parentId, color);
}
