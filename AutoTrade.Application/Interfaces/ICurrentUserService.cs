using System;
using System.Collections.Generic;
using System.Text;

namespace AutoTrade.Application.Interfaces;

public interface ICurrentUserService
{
    // İsteği yapan kullanıcının Id'si (token yoksa null)
    Guid? UserId { get; }
}