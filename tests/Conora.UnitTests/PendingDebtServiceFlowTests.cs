using System.Linq.Expressions;
using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Repository.Interface;
using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

/// <summary>
/// ApplyMany records the link; ReverseForEntry restores exactly those amounts.
/// </summary>
public class PendingDebtServiceFlowTests
{
    [Fact]
    public async Task ApplyMany_then_ReverseForEntry_restores_each_debt()
    {
        var categoryId = Guid.NewGuid();
        var first = PendingDebt.Open("2026-08", categoryId, 650m);
        var second = PendingDebt.Open("2026-09", categoryId, 400m);
        var repo = new MemoryFinanceRepository([first, second]);
        var service = new PendingDebtService(repo, budgets: null!);
        var entryId = Guid.NewGuid();
        var paidOn = new DateTime(2026, 12, 6, 15, 0, 0, DateTimeKind.Utc);

        await service.ApplyManyAsync([first.Id, second.Id], categoryId, 800m, entryId, paidOn, CancellationToken.None);

        Assert.Equal(0m, first.OpenAmount);
        Assert.NotNull(first.PaidAt);
        Assert.Equal(250m, second.OpenAmount);
        Assert.Null(second.PaidAt);
        Assert.Equal(2, repo.Payments.Count);
        Assert.Equal(650m, repo.Payments.Single(p => p.PendingDebtId == first.Id).Amount);
        Assert.Equal(150m, repo.Payments.Single(p => p.PendingDebtId == second.Id).Amount);

        await service.ReverseForEntryAsync(entryId, CancellationToken.None);

        Assert.Equal(650m, first.OpenAmount);
        Assert.Null(first.PaidAt);
        Assert.Equal(400m, second.OpenAmount);
        Assert.Null(second.PaidAt);
        Assert.All(repo.Payments, p => Assert.NotNull(p.DeletedAt));
    }

    [Fact]
    public async Task ReverseForEntry_is_noop_when_entry_has_no_payment_links()
    {
        var debt = PendingDebt.Open("2026-08", Guid.NewGuid(), 100m);
        debt.ApplyPayment(40m);
        var repo = new MemoryFinanceRepository([debt]);
        var service = new PendingDebtService(repo, budgets: null!);

        await service.ReverseForEntryAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(60m, debt.OpenAmount);
        Assert.Empty(repo.Payments);
    }

    private sealed class MemoryFinanceRepository : IFinanceRepository
    {
        private readonly Dictionary<Guid, PendingDebt> _debts;
        public List<PendingDebtPayment> Payments { get; } = [];

        public MemoryFinanceRepository(IEnumerable<PendingDebt> debts)
            => _debts = debts.ToDictionary(d => d.Id);

        public Task<T?> GetAsync<T>(Guid id, CancellationToken ct = default) where T : ModelBase, ITenantOwned
        {
            if (typeof(T) == typeof(PendingDebt) && _debts.TryGetValue(id, out var debt))
                return Task.FromResult((T?)(object)debt);
            return Task.FromResult<T?>(null);
        }

        public Task<List<T>> ListAsync<T>(
            Expression<Func<T, bool>>? predicate = null,
            CancellationToken ct = default,
            bool track = false) where T : ModelBase, ITenantOwned
        {
            if (typeof(T) != typeof(PendingDebtPayment))
                return Task.FromResult(new List<T>());

            IEnumerable<PendingDebtPayment> rows = Payments.Where(p => p.DeletedAt is null);
            if (predicate is not null)
            {
                var compiled = (predicate as Expression<Func<PendingDebtPayment, bool>>)?.Compile()
                               ?? throw new InvalidOperationException("Unexpected predicate type.");
                rows = rows.Where(compiled);
            }

            return Task.FromResult(rows.Cast<T>().ToList());
        }

        public void Add<T>(T entity) where T : ModelBase, ITenantOwned
        {
            if (entity is PendingDebtPayment payment)
                Payments.Add(payment);
            else
                throw new NotSupportedException(typeof(T).Name);
        }

        public void SoftDelete<T>(T entity) where T : ModelBase, ITenantOwned
        {
            entity.DeletedAt = DateTime.UtcNow;
        }

        public void AddRange<T>(IEnumerable<T> entities) where T : ModelBase, ITenantOwned
            => throw new NotSupportedException();

        public Task<T?> FirstOrDefaultAsync<T>(Expression<Func<T, bool>> predicate, CancellationToken ct = default, bool track = true)
            where T : ModelBase, ITenantOwned => throw new NotSupportedException();

        public Task<List<TResult>> QueryAsync<T, TResult>(Func<IQueryable<T>, IQueryable<TResult>> shape, CancellationToken ct = default)
            where T : ModelBase, ITenantOwned => throw new NotSupportedException();

        public Task<int> CountAsync<T>(Expression<Func<T, bool>>? predicate = null, CancellationToken ct = default)
            where T : ModelBase, ITenantOwned => throw new NotSupportedException();

        public Task<bool> AnyAsync<T>(Expression<Func<T, bool>> predicate, CancellationToken ct = default)
            where T : ModelBase, ITenantOwned => throw new NotSupportedException();

        public Task<decimal> SumAsync<T>(Expression<Func<T, bool>> predicate, Expression<Func<T, decimal>> selector, CancellationToken ct = default)
            where T : ModelBase, ITenantOwned => throw new NotSupportedException();

        public Task<T?> FirstOrDefaultForUsuariosAsync<T>(
            IReadOnlyCollection<Guid> allowedUsuarioIds,
            Expression<Func<T, bool>> predicate,
            CancellationToken ct = default) where T : ModelBase, ITenantOwned => throw new NotSupportedException();

        public Task<List<T>> ListForUsuariosAsync<T>(
            IReadOnlyCollection<Guid> allowedUsuarioIds,
            Expression<Func<T, bool>> predicate,
            CancellationToken ct = default,
            bool track = false) where T : ModelBase, ITenantOwned => throw new NotSupportedException();

        public Task<List<TResult>> QueryForUsuariosAsync<T, TResult>(
            IReadOnlyCollection<Guid> allowedUsuarioIds,
            Func<IQueryable<T>, IQueryable<TResult>> shape,
            CancellationToken ct = default) where T : ModelBase, ITenantOwned => throw new NotSupportedException();

        public Task<T?> FirstOrDefaultGlobalByKeyAsync<T>(Expression<Func<T, bool>> naturalKeyPredicate, CancellationToken ct = default)
            where T : ModelBase, ITenantOwned => throw new NotSupportedException();

        public Task<int> SetCategorySharingForUsuarioAsync(Guid usuarioId, SharingScope scope, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<int> SetLifeProjectScopeForUsuarioAsync(Guid usuarioId, LifeProjectScope scope, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<List<Category>> ListGroupCategoriesAsync(IReadOnlyCollection<Guid> usuarioIds, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<bool> AnyForUsuariosAsync<T>(
            IReadOnlyCollection<Guid> allowedUsuarioIds,
            Expression<Func<T, bool>> predicate,
            CancellationToken ct = default) where T : ModelBase, ITenantOwned => throw new NotSupportedException();

        public Task InsertCategoryReplicaAsync(CategoryReplicaInsert row, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task AlignCategoryReplicaAsync(Guid categoryId, CategoryReplicaAlign row, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task RestoreCategoryReplicaAsync(Guid categoryId, CategoryReplicaAlign row, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task SoftDeleteFamilyReplicasAsync(
            Guid familyKey,
            IReadOnlyCollection<Guid> usuarioIds,
            Guid? exceptCategoryId,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task SetCategoryPendingReviewAsync(
            IReadOnlyCollection<Guid> categoryIds,
            bool isPendingReview,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task SetCategoryDisplayNumberAsync(Guid categoryId, string? displayNumber, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task ReassignCategoryCreatorAsync(Guid fromUsuarioId, Guid toUsuarioId, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
