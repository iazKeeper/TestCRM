using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace TestCRM.Web.Services;

/// <summary>Телефон и код подтверждения: общая часть входа, регистрации и записи.</summary>
public class PhoneInput
{
    [Display(Name = "Номер телефона")]
    [Required(ErrorMessage = "Укажите номер телефона")]
    public string? Phone { get; set; }

    [Display(Name = "Код подтверждения")]
    [Required(ErrorMessage = "Введите код подтверждения")]
    public string? Code { get; set; }

    /// <summary>Проверяет телефон и код. Возвращает нормализованный номер или null, а ошибки кладёт в ModelState.</summary>
    public string? Verify(ModelStateDictionary modelState, string prefix)
    {
        var phone = PhoneVerification.NormalizePhone(Phone);
        if (phone is null && !string.IsNullOrWhiteSpace(Phone))
            modelState.AddModelError($"{prefix}.{nameof(Phone)}", "Номер не распознан. Пример: +7 999 123-45-67");

        if (!PhoneVerification.IsCodeValid(Code) && !string.IsNullOrWhiteSpace(Code))
            modelState.AddModelError($"{prefix}.{nameof(Code)}", "Неверный код");

        return modelState.IsValid ? phone : null;
    }
}

public class PersonInput : PhoneInput
{
    [Display(Name = "Имя")]
    [Required(ErrorMessage = "Укажите имя")]
    [StringLength(100, ErrorMessage = "Не длиннее 100 символов")]
    public string? FirstName { get; set; }

    [Display(Name = "Фамилия")]
    [Required(ErrorMessage = "Укажите фамилию")]
    [StringLength(100, ErrorMessage = "Не длиннее 100 символов")]
    public string? LastName { get; set; }
}
