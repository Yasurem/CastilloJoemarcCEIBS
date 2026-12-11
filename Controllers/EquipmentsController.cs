using InventoryMvcApp.Data;
using InventoryMvcApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace InventoryMvcApp.Controllers;

public class EquipmentsController : Controller
{
    private readonly InventoryDbContext _context;
    public EquipmentsController(InventoryDbContext context) => _context = context;

    public async Task<IActionResult> Index(string? searchString, int? categoryId)
    {
        var query = _context.Equipments
            .Include(e => e.Category)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchString))
        {
            var term = searchString.Trim().ToLower();
            query = query.Where(e =>
                e.ItemName.ToLower().Contains(term) ||
                e.AssetTag.ToLower().Contains(term));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(e => e.CategoryId == categoryId.Value);
        }

        ViewBag.Categories = new SelectList(
            await _context.Categories.OrderBy(c => c.Name).ToListAsync(),
            "Id", "Name", categoryId);
        ViewBag.CurrentSearch = searchString;

        return View(await query.OrderBy(e => e.AssetTag).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var equipment = await _context.Equipments
            .Include(e => e.Category)
            .Include(e => e.BorrowRecords)
                .ThenInclude(b => b.Borrower)
            .FirstOrDefaultAsync(e => e.Id == id);

        return equipment == null ? NotFound() : View(equipment);
    }

    public async Task<IActionResult> Create()
    {
        await PopulateCategoriesDropDownAsync();
        return View(new Equipment
        {
            DateAcquired = DateTime.Today,
            IsOperational = true,
            TotalQuantity = 1,
            AvailableStock = 1
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Equipment equipment)
    {
        equipment.AssetTag = equipment.AssetTag.Trim();
        await ValidateEquipmentAsync(equipment);

        if (!ModelState.IsValid)
        {
            await PopulateCategoriesDropDownAsync(equipment.CategoryId);
            return View(equipment);
        }

        _context.Equipments.Add(equipment);
        await _context.SaveChangesAsync();
        TempData["Success"] = $"Equipment '{equipment.ItemName}' ({equipment.AssetTag}) added.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var equipment = await _context.Equipments.FindAsync(id);
        if (equipment == null) return NotFound();

        await PopulateCategoriesDropDownAsync(equipment.CategoryId);
        return View(equipment);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, Equipment equipment)
    {
        if (id != equipment.Id) return BadRequest();

        equipment.AssetTag = equipment.AssetTag.Trim();
        await ValidateEquipmentAsync(equipment, excludeId: equipment.Id);

        if (!ModelState.IsValid)
        {
            await PopulateCategoriesDropDownAsync(equipment.CategoryId);
            return View(equipment);
        }

        _context.Equipments.Update(equipment);
        await _context.SaveChangesAsync();
        TempData["Success"] = $"Equipment '{equipment.ItemName}' ({equipment.AssetTag}) updated.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Delete(int id)
    {
        var equipment = await _context.Equipments
            .Include(e => e.Category)
            .Include(e => e.BorrowRecords)
            .FirstOrDefaultAsync(e => e.Id == id);

        return equipment == null ? NotFound() : View(equipment);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var equipment = await _context.Equipments
            .Include(e => e.Category)
            .Include(e => e.BorrowRecords)
            .FirstOrDefaultAsync(e => e.Id == id);

        if (equipment == null) return NotFound();

        if (equipment.BorrowRecords.Any())
        {
            ModelState.AddModelError(string.Empty,
                "Cannot delete this equipment because it has existing borrow records.");
            return View("Delete", equipment);
        }

        _context.Equipments.Remove(equipment);
        await _context.SaveChangesAsync();
        TempData["Success"] = $"Equipment '{equipment.ItemName}' ({equipment.AssetTag}) deleted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task PopulateCategoriesDropDownAsync(int? selectedCategoryId = null)
    {
        var categories = await _context.Categories.OrderBy(c => c.Name).ToListAsync();
        ViewBag.CategoryId = new SelectList(categories, "Id", "Name", selectedCategoryId);
    }

    private async Task ValidateEquipmentAsync(Equipment equipment, int? excludeId = null)
    {
        if (equipment.AvailableStock > equipment.TotalQuantity)
        {
            ModelState.AddModelError(nameof(Equipment.AvailableStock),
                "Available stock cannot exceed total quantity.");
        }

        var normalizedTag = equipment.AssetTag.ToLower();
        var duplicateExists = await _context.Equipments.AnyAsync(e =>
            e.AssetTag.ToLower() == normalizedTag &&
            (!excludeId.HasValue || e.Id != excludeId.Value));

        if (duplicateExists)
        {
            ModelState.AddModelError(nameof(Equipment.AssetTag),
                $"Asset Tag '{equipment.AssetTag}' already exists.");
        }
    }
}
