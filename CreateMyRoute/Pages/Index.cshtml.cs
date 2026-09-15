using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Linq;

namespace CreateMyRoute.Pages
{
    public class IndexModel : PageModel
    {
        [BindProperty]
        public List<string> SelectedOptions { get; set; } = new();

        [BindProperty]
        public string From { get; set; } = "";

        [BindProperty]
        public string To { get; set; } = "";

        public List<string> AllOptions = new()
        {
            "Tarihi Yerler", "Doğal Güzellikler", "Müzeler", "Alışveriş Merkezleri", "Yöresel Lezzetler"
        };

        public void OnGet()
        {
        }

        public IActionResult OnPost()
        {
            TempData["SelectedOptions"] = string.Join(",", SelectedOptions);
            TempData["From"] = From;
            TempData["To"] = To;

            return RedirectToPage("/Result");
        }
    }
}