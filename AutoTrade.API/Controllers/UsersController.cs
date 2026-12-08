using AutoTrade.API.Filters;
using AutoTrade.Application.Constants;
using AutoTrade.Application.DTOs;
using AutoTrade.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AutoTrade.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class UserController : ControllerBase
{
    private readonly IUserService _userService;

    public UserController(IUserService userService)
    {
        _userService = userService;
    }

    [HttpPost]
    [HasPermission(Permissions.Users.Create)]
    public async Task<IActionResult> Create([FromBody] UserCreateDto dto)
    {
        var result = await _userService.CreateUserAsync(dto);

        if (result.Errors != null && result.Errors.Any())
            return StatusCode(result.StatusCode, result);

        return CreatedAtAction(nameof(GetById), new { id = result.Data!.Id }, result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Users.Read)]
    public async Task<IActionResult> GetById(Guid id)
    {
        var result = await _userService.GetByIdAsync(id);
        return StatusCode(result.StatusCode, result);
    }

    [HttpGet]
    [HasPermission(Permissions.Users.Read)]
    public async Task<IActionResult> GetAll()
    {
        var result = await _userService.GetAllAsync();
        return StatusCode(result.StatusCode, result);
    }
}