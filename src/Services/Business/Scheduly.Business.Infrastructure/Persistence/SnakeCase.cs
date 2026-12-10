using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Scheduly.Business.Infrastructure.Persistence;

internal static class SnakeCase
{
    public static void Apply(ModelBuilder builder)
    {
        foreach (var entity in builder.Model.GetEntityTypes())
        {
            if (entity.IsOwned())
            {
                foreach (var property in entity.GetProperties())
                {
                    property.SetColumnName(property.IsPrimaryKey() ? "id" : ToSnake(property.Name));
                }

                continue;
            }

            var tableName = entity.GetTableName();
            if (string.IsNullOrEmpty(tableName))
            {
                continue;
            }

            entity.SetTableName(ToSnake(tableName));
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(ToSnake(property.Name));
            }
        }
    }

    public static string ToSnake(string value)
    {
        var builder = new StringBuilder(value.Length + 8);
        for (var i = 0; i < value.Length; i++)
        {
            var character = value[i];
            if (char.IsUpper(character))
            {
                if (i > 0 && value[i - 1] != '_')
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(character));
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
