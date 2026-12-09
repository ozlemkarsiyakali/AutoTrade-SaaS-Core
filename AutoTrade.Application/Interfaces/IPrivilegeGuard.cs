using System;
using System.Collections.Generic;
using System.Text;

namespace AutoTrade.Application.Interfaces;

public interface IPrivilegeGuard
{
    // Verilmek istenen izinler geçerli mi ve çağıran bunların hepsine sahip mi?  Sorun varsa (durum kodu, mesaj) döner, sorun yoksa null.
    Task<(int StatusCode, string Message)?> CheckCanGrantPermissionsAsync(IEnumerable<string>? permissions);

    // Rollerin içerdiği tüm izinlere çağıran sahip mi? mustExist = true ise bulunamayan rol hata sayılır.
    Task<(int StatusCode, string Message)?> CheckCanManageRolesAsync(IEnumerable<Guid> roleIds, bool mustExist = true);
}