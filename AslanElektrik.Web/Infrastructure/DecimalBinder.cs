using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AslanElektrik.Web.Infrastructure;

/// <summary>
/// tr-TR kültüründe "12.5" değeri 125 olarak okunur. Bu bağlayıcı hem "12,5" hem "12.5" biçimini doğru çözer
/// (type="number" alanlar nokta gönderir).
/// </summary>
public class DecimalBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext ctx)
    {
        var value = ctx.ValueProvider.GetValue(ctx.ModelName);
        if (value == ValueProviderResult.None) return Task.CompletedTask;
        ctx.ModelState.SetModelValue(ctx.ModelName, value);
        var raw = value.FirstValue;
        var nullable = Nullable.GetUnderlyingType(ctx.ModelType) != null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            if (nullable) ctx.Result = ModelBindingResult.Success(null);
            else ctx.Result = ModelBindingResult.Success(0m);
            return Task.CompletedTask;
        }
        var d = Tr.ParseDecimal(raw);
        if (d is null) ctx.ModelState.TryAddModelError(ctx.ModelName, "Geçerli bir sayı girin.");
        else ctx.Result = ModelBindingResult.Success(d.Value);
        return Task.CompletedTask;
    }
}

public class DecimalBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        context.Metadata.ModelType == typeof(decimal) || context.Metadata.ModelType == typeof(decimal?) ? new DecimalBinder() : null;
}
