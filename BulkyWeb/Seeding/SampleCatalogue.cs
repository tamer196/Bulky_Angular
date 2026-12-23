using BulkyBook.Models;
using BulkyBooks.Models;

namespace BulkyBookWeb.Seeding
{
    /// <summary>
    /// Invented sample data (no real people, books or companies). Cover images are the SVG files in wwwroot/images/covers,
    /// served by the API itself under /images/covers/.
    /// </summary>
    public static class SampleCatalogue
    {
        public const string CoverPathPrefix = "/images/covers/";

        public static readonly string[] CategoryNames =
            ["Fiction", "Science Fiction", "Mystery", "History", "Science", "Children"];

        // Title, author, index into CategoryNames. The cover of book n is book-nn.svg (n = position + 1).
        private static readonly (string Title, string Author, int Category)[] Books =
        [
            ("The Lantern Keeper", "Mira Alden", 0),
            ("Salt and Starlight", "Joss Marren", 0),
            ("A Quiet Year in Harrowgate", "Ines Corvall", 0),
            ("The Cartographer's Daughter", "Teo Ashby", 0),
            ("Orbit of Small Things", "Neve Calder", 1),
            ("The Last Signal from Vesta", "Rho Halvorsen", 1),
            ("Glass Cities", "Anselm Voss", 1),
            ("Memory Garden Protocol", "Yuki Penrose", 1),
            ("The Clockmaker's Alibi", "Dara Whitlock", 2),
            ("Murder at Fennimore Pier", "Colm Hartigan", 2),
            ("The Ninth Key", "Selene Brandt", 2),
            ("Quiet Rooms", "Oren Falk", 2),
            ("Rivers of Paper: A History of Printing", "Lena Okafor", 3),
            ("The Salt Roads", "Hugo Marchetti", 3),
            ("Bridges, Walls and Ferries", "Priya Venkman", 3),
            ("Winter Quarters", "Gideon Pryce", 3),
            ("How Clouds Remember", "Amara Lindqvist", 4),
            ("The Small Mathematics of Bees", "Felix Dorrance", 4),
            ("Deep Time for Beginners", "Noor Castellan", 4),
            ("Atlas of Quiet Stars", "Ivo Brannigan", 4),
            ("Pip and the Paper Boat", "Tilly Marsh", 5),
            ("The Very Patient Dragon", "Benji Okoro", 5),
            ("Moonbeam Bakery", "Clara Dunmore", 5),
            ("The Hedgehog Who Counted Stars", "Odile Frost", 5),
        ];

        public static IReadOnlyList<Category> CreateCategories() =>
            CategoryNames.Select((name, index) => new Category { Name = name, DisplayOrder = index + 1 }).ToList();

        /// <summary>The books, linked to the given categories (same order as <see cref="CategoryNames"/>).</summary>
        public static IReadOnlyList<Product> CreateProducts(IReadOnlyList<Category> categories) =>
            Books.Select((book, index) =>
            {
                var number = index + 1;
                var listPrice = 18 + (index % 8) * 3.5;
                return new Product
                {
                    Title = book.Title,
                    Author = book.Author,
                    Description = $"{book.Title} by {book.Author}: an invented title for the Bulky sample catalogue.",
                    ISBN = $"978-0-00-{number:D6}",
                    ListPrice = listPrice,
                    Price = Math.Round(listPrice * 0.95, 2),
                    Price50 = Math.Round(listPrice * 0.85, 2),
                    Price100 = Math.Round(listPrice * 0.75, 2),
                    CategoryId = categories[book.Category].Id,
                    ImageUrl = $"{CoverPathPrefix}book-{number:D2}.svg",
                };
            }).ToList();

        public static IReadOnlyList<Company> CreateCompanies() =>
        [
            new Company
            {
                Name = "Northwind Reading Club",
                StreetAddress = "12 Example Street",
                City = "Springfield",
                State = "IL",
                PostalCode = "00001",
                PhoneNumber = "555-0100",
            },
            new Company
            {
                Name = "Lighthouse Book Distributors",
                StreetAddress = "7 Sample Avenue",
                City = "Rivertown",
                State = "OR",
                PostalCode = "00002",
                PhoneNumber = "555-0101",
            },
        ];
    }
}
