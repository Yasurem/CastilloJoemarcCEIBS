using InventoryMvcApp.Data;
using InventoryMvcApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace InventoryMvcApp.Controllers;

public class BorrowRecordsController : Controller
{
    private readonly InventoryDbContext _context;
    public BorrowRecordsController(InventoryDbContext context) => _context = context;

    public async Task<IActionResult> Index()
    {
        var records = await _context.BorrowRecords
            .Include(b => b.Borrower)
            .Include(b => b.Equipment)
                .ThenInclude(e => e!.Category)
            .OrderByDescending(b => b.BorrowDate)
            .ThenByDescending(b => b.Id)
            .ToListAsync();

        return View(records);
    }

    public async Task<IActionResult> Create()
    {
        await PopulateDropDownsAsync();
        return View(new BorrowRecord
        {
            BorrowDate = DateTime.Today,
            Quantity = 1
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(BorrowRecord borrowRecord)
    {
        var equipment = await _context.Equipments.FindAsync(borrowRecord.EquipmentId);

        if (equipment == null)
        {
            ModelState.AddModelError(nameof(BorrowRecord.EquipmentId), "Selected equipment was not found.");
        }
        else if (!equipment.IsOperational)
        {
            ModelState.AddModelError(string.Empty,
                $"Cannot borrow '{equipment.ItemName}' ({equipment.AssetTag}) because it is currently Under Repair (not operational).");
        }
        else if (equipment.AvailableStock < borrowRecord.Quantity)
        {
            ModelState.AddModelError(string.Empty,
                $"Insufficient stock for '{equipment.ItemName}' ({equipment.AssetTag}). Requested: {borrowRecord.Quantity}, Available: {equipment.AvailableStock}.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateDropDownsAsync(borrowRecord.BorrowerId, borrowRecord.EquipmentId);
            return View(borrowRecord);
        }

        equipment!.AvailableStock -= borrowRecord.Quantity;
        borrowRecord.IsReturned = false;

        _context.BorrowRecords.Add(borrowRecord);
        await _context.SaveChangesAsync();

        TempData["Success"] = $"Borrowed {borrowRecord.Quantity} unit(s) of {equipment.ItemName} ({equipment.AssetTag}). Remaining stock: {equipment.AvailableStock}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(int id)
    {
        var record = await _context.BorrowRecords
            .Include(b => b.Equipment)
            .FirstOrDefaultAsync(b => b.Id == id);

        if (record == null) return NotFound();

        if (!record.IsReturned && record.Equipment != null)
        {
            record.IsReturned = true;
            record.Equipment.AvailableStock = Math.Min(
                record.Equipment.TotalQuantity,
                record.Equipment.AvailableStock + record.Quantity);

            await _context.SaveChangesAsync();
            TempData["Success"] = $"Returned {record.Quantity} unit(s) of {record.Equipment.ItemName} ({record.Equipment.AssetTag}). Available stock restored to {record.Equipment.AvailableStock}.";
        }

        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var record = await _context.BorrowRecords.FindAsync(id);
        if (record == null) return NotFound();

        await PopulateDropDownsAsync(record.BorrowerId, record.EquipmentId);
        return View(record);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, BorrowRecord borrowRecord)
    {
        if (id != borrowRecord.Id) return BadRequest();

        var existing = await _context.BorrowRecords
            .Include(b => b.Equipment)
            .FirstOrDefaultAsync(b => b.Id == id);

        if (existing == null) return NotFound();

        if (existing.IsReturned)
        {
            if (existing.EquipmentId != borrowRecord.EquipmentId || existing.Quantity != borrowRecord.Quantity)
            {
                ModelState.AddModelError(string.Empty,
                    "Cannot change equipment or quantity on an already-returned borrow record.");
            }
        }
        else
        {
            var targetEquipment = existing.EquipmentId == borrowRecord.EquipmentId
                ? existing.Equipment
                : await _context.Equipments.FindAsync(borrowRecord.EquipmentId);

            if (targetEquipment == null)
            {
                ModelState.AddModelError(nameof(BorrowRecord.EquipmentId), "Selected equipment was not found.");
            }
            else if (!targetEquipment.IsOperational)
            {
                ModelState.AddModelError(string.Empty,
                    $"Cannot borrow '{targetEquipment.ItemName}' ({targetEquipment.AssetTag}) because it is currently Under Repair (not operational).");
            }
            else
            {
                var availableForEdit = existing.EquipmentId == borrowRecord.EquipmentId
                    ? targetEquipment.AvailableStock + existing.Quantity
                    : targetEquipment.AvailableStock;

                if (availableForEdit < borrowRecord.Quantity)
                {
                    ModelState.AddModelError(string.Empty,
                        $"Insufficient stock for '{targetEquipment.ItemName}' ({targetEquipment.AssetTag}). Requested: {borrowRecord.Quantity}, Available: {availableForEdit}.");
                }
            }
        }

        if (!ModelState.IsValid)
        {
            await PopulateDropDownsAsync(borrowRecord.BorrowerId, borrowRecord.EquipmentId);
            return View(borrowRecord);
        }

        if (!existing.IsReturned)
        {
            if (existing.Equipment != null)
            {
                existing.Equipment.AvailableStock = Math.Min(
                    existing.Equipment.TotalQuantity,
                    existing.Equipment.AvailableStock + existing.Quantity);
            }

            var newEquipment = existing.EquipmentId == borrowRecord.EquipmentId
                ? existing.Equipment
                : await _context.Equipments.FindAsync(borrowRecord.EquipmentId);

            if (newEquipment != null)
            {
                newEquipment.AvailableStock -= borrowRecord.Quantity;
            }
        }

        existing.BorrowerId = borrowRecord.BorrowerId;
        existing.EquipmentId = borrowRecord.EquipmentId;
        existing.Quantity = borrowRecord.Quantity;
        existing.BorrowDate = borrowRecord.BorrowDate;

        await _context.SaveChangesAsync();
        TempData["Success"] = $"Borrow record #{existing.Id} updated.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Delete(int id)
    {
        var record = await _context.BorrowRecords
            .Include(b => b.Borrower)
            .Include(b => b.Equipment)
            .FirstOrDefaultAsync(b => b.Id == id);

        return record == null ? NotFound() : View(record);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var record = await _context.BorrowRecords
            .Include(b => b.Equipment)
            .FirstOrDefaultAsync(b => b.Id == id);

        if (record == null) return NotFound();

        if (!record.IsReturned && record.Equipment != null)
        {
            record.Equipment.AvailableStock = Math.Min(
                record.Equipment.TotalQuantity,
                record.Equipment.AvailableStock + record.Quantity);
        }

        _context.BorrowRecords.Remove(record);
        await _context.SaveChangesAsync();

        TempData["Success"] = $"Borrow record #{record.Id} deleted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task PopulateDropDownsAsync(int? selectedBorrowerId = null, int? selectedEquipmentId = null)
    {
        var borrowers = await _context.Borrowers
            .OrderBy(b => b.FullName)
            .Select(b => new
            {
                b.Id,
                Display = $"{b.FullName} ({b.IdNumber})"
            })
            .ToListAsync();

        var equipments = await _context.Equipments
            .OrderBy(e => e.AssetTag)
            .Select(e => new
            {
                e.Id,
                Display = $"{e.AssetTag} - {e.ItemName} (Stock: {e.AvailableStock}/{e.TotalQuantity} | {(e.IsOperational ? "Operational" : "Under Repair")})"
            })
            .ToListAsync();

        ViewBag.BorrowerId = new SelectList(borrowers, "Id", "Display", selectedBorrowerId);
        ViewBag.EquipmentId = new SelectList(equipments, "Id", "Display", selectedEquipmentId);
    }
}
