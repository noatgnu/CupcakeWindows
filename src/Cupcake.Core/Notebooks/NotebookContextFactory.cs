using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Cupcake.Core.Notebooks;

public sealed class NotebookContextFactory : IDesignTimeDbContextFactory<NotebookContext>
{
    public NotebookContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<NotebookContext>().UseSqlite("Data Source=:memory:").Options);
}
