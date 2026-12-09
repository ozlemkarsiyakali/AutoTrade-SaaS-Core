using AutoTrade.Application.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace AutoTrade.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class CustomBaseController : ControllerBase
{
    [NonAction]
    public IActionResult CreateActionResult<T>(CustomResponseDto<T> response)
    {
        if (response.StatusCode == 204)
            return NoContent();

        return new ObjectResult(response) { StatusCode = response.StatusCode };
    }

    [NonAction]
    public IActionResult CreateActionResult<T>(T data, int statusCode = 200)
    {
        return new ObjectResult(data) { StatusCode = statusCode };
    }

    [NonAction]
    public IActionResult CreateActionResult(int statusCode = 204)
    {
        return new ObjectResult(null) { StatusCode = statusCode };
    }
}