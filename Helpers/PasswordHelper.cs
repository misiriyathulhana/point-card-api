using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Project.Helpers
{
    public static class PasswordHelper
    {
        public static byte[] Hash(string plain)
        {
            using (var sha = SHA256.Create())
                return sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(plain));
        }
    }
}
