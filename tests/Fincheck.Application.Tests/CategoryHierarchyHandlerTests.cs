using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Common;
using Fincheck.Application.Features.Categories;
using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;
using FluentAssertions;
using NSubstitute;

namespace Fincheck.Application.Tests;

public class CategoryHierarchyHandlerTests
{
    private readonly ICategoryRepository _categories = Substitute.For<ICategoryRepository>();
    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly TenantId _tenantId = TenantId.New();

    private CreateCategoryCommandHandler CreateCreateSut() =>
        new(_categories, _tenantContext, _uow);

    private UpdateCategoryCommandHandler CreateUpdateSut() =>
        new(_categories, _tenantContext, _uow);

    public CategoryHierarchyHandlerTests()
    {
        _tenantContext.HasTenant.Returns(true);
        _tenantContext.TenantId.Returns(_tenantId);
    }

    [Fact]
    public async Task Create_UnderRoot_Succeeds()
    {
        var root = Category.Create(_tenantId, "Marketing").Value;
        _categories.GetByIdAsync(root.Id, _tenantId, Arg.Any<CancellationToken>())
            .Returns(root);

        Category? added = null;
        _categories.When(x => x.AddAsync(Arg.Any<Category>(), Arg.Any<CancellationToken>()))
            .Do(ci => added = ci.Arg<Category>());

        var result = await CreateCreateSut().Handle(
            new CreateCategoryCommand("Google Ads", "#3366ff", root.Id.Value),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        added.Should().NotBeNull();
        added!.ParentId.Should().Be(root.Id);
        added.Name.Should().Be("Google Ads");
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_UnderSubcategory_Fails()
    {
        var root = Category.Create(_tenantId, "Marketing").Value;
        var child = Category.Create(_tenantId, "Google Ads").Value;
        child.AssignParent(root).IsSuccess.Should().BeTrue();

        _categories.GetByIdAsync(child.Id, _tenantId, Arg.Any<CancellationToken>())
            .Returns(child);

        var result = await CreateCreateSut().Handle(
            new CreateCategoryCommand("Brand", null, child.Id.Value),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ApplicationErrors.Category.InvalidParent);
        await _categories.DidNotReceive().AddAsync(Arg.Any<Category>(), Arg.Any<CancellationToken>());
        await _uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_SelfParent_Fails()
    {
        var category = Category.Create(_tenantId, "Marketing").Value;
        _categories.GetByIdAsync(category.Id, _tenantId, Arg.Any<CancellationToken>())
            .Returns(category);
        _categories.ListByTenantAsync(_tenantId, Arg.Any<CancellationToken>())
            .Returns([category]);

        var result = await CreateUpdateSut().Handle(
            new UpdateCategoryCommand(category.Id.Value, "Marketing", null, category.Id.Value),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ApplicationErrors.Category.InvalidParent);
        category.ParentId.Should().BeNull();
        await _uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
