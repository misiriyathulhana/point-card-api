using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Http;
using ultrapos.Models;

namespace ultrapos.Controllers
{
    public class MembersController : ApiController
    {
        private string connString = ConfigurationManager.ConnectionStrings["MyConnection"].ConnectionString;

        // 1️⃣ Register new member and link to existing loyalty card
        [HttpPost]
        [Route("api/members/register")]
        public IHttpActionResult Register(MemberModel member)
        {
            using (SqlConnection con = new SqlConnection(connString))
            {
                try
                {
                    // RegNo will be set to the entered mobile number after validation below
                    string newRegNo;

                    // Hardcoded CardID
                    string hardcodedCardId = "LC1001";

                    // ----------------------------
                    // Required Field Validation
                    // ----------------------------

                    if (string.IsNullOrWhiteSpace(member.MemberName))
                        return BadRequest("Member name is required.");

                    if (!System.Text.RegularExpressions.Regex.IsMatch(member.MemberName, @"^[a-zA-Z\s]+$"))
                        return BadRequest("Member name should contain only letters.");

                    if (member.Dob != null && member.Dob > DateTime.Now)
                        return BadRequest("Date of birth cannot be in the future.");

                    if (!string.IsNullOrEmpty(member.Sex))
                    {
                        if (member.Sex != "Male" && member.Sex != "Female")
                            return BadRequest("Gender must be Male or Female.");
                    }

                    if (!string.IsNullOrWhiteSpace(member.Email))
                    {
                        if (!System.Text.RegularExpressions.Regex.IsMatch(member.Email,
                            @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                            return BadRequest("Invalid email format.");
                    }

                    if (!string.IsNullOrEmpty(member.ResPhone))
                    {
                        if (!System.Text.RegularExpressions.Regex.IsMatch(member.ResPhone, @"^\d+$"))
                            return BadRequest("Landline must contain only numbers.");
                    }

                    if (string.IsNullOrWhiteSpace(member.MobileNo1))
                        return BadRequest("Mobile number is required.");

                    if (string.IsNullOrWhiteSpace(member.Password) ||
                        string.IsNullOrWhiteSpace(member.ConfirmPassword))
                        return BadRequest("Password and Confirm Password are required.");

                    if (member.Password != member.ConfirmPassword)
                        return BadRequest("Password and Confirm Password do not match.");

                    // ----------------------------
                    // UAE Mobile Validation
                    // Format: 971558503201
                    // 12 digits, starts with 96 or 97
                    // ----------------------------

                    string mobile = member.MobileNo1.Trim().Replace(" ", "");

                    if (!System.Text.RegularExpressions.Regex.IsMatch(mobile, @"^\d+$"))
                        return BadRequest("Mobile number must contain only digits.");

                    // Must be exactly 12 digits and start with 96 or 97
                    if (!System.Text.RegularExpressions.Regex.IsMatch(mobile, @"^(96|97)\d{10}$"))
                        return BadRequest("Mobile number must be 12 digits and start with 96 or 97.");

                    // ----------------------------
                    // RegNo = entered Mobile Number (same value)
                    // ----------------------------
                    newRegNo = mobile;

                    // ----------------------------
                    // Open Database Connection
                    // ----------------------------

                    con.Open();

                    // ----------------------------
                    // Check Duplicate Email
                    // ----------------------------

                    if (!string.IsNullOrWhiteSpace(member.Email))
                    {
                        string emailCheckQuery = @"SELECT COUNT(*) FROM points_registration WHERE email = @Email";

                        SqlCommand emailCmd = new SqlCommand(emailCheckQuery, con);
                        emailCmd.Parameters.AddWithValue("@Email", member.Email);

                        int emailUsed = (int)emailCmd.ExecuteScalar();

                        if (emailUsed > 0)
                            return BadRequest("This email is already registered.");
                    }

                    // ----------------------------
                    // Check Duplicate Mobile (this also guarantees RegNo uniqueness,
                    // since RegNo == mobile)
                    // ----------------------------

                    string phoneCheckQuery = @"
SELECT COUNT(*)
FROM points_registration
WHERE mobileNo1 = @mobileNo1";

                    SqlCommand phoneCmd = new SqlCommand(phoneCheckQuery, con);

                    phoneCmd.Parameters.AddWithValue("@mobileNo1", mobile);
                    int phoneUsed = (int)phoneCmd.ExecuteScalar();

                    if (phoneUsed > 0)
                        return BadRequest("This phone number is already linked with another member.");

                    // ----------------------------
                    // Also check Duplicate RegNo explicitly (defensive, in case
                    // regNo and mobileNo1 ever get out of sync)
                    // ----------------------------

                    string regNoCheckQuery = @"SELECT COUNT(*) FROM points_registration WHERE regNo = @regNo";

                    SqlCommand regNoCmd = new SqlCommand(regNoCheckQuery, con);
                    regNoCmd.Parameters.AddWithValue("@regNo", newRegNo);

                    int regNoUsed = (int)regNoCmd.ExecuteScalar();

                    if (regNoUsed > 0)
                        return BadRequest("A member with this ID already exists.");

                    // ----------------------------
                    // Insert Member
                    // ----------------------------

                    string insertQuery = @"
            INSERT INTO points_registration
            (regNo, regDate, memberName, dob, Nationality, Sex, resPhone, mobileNo1, mobileNo2,
             postBox, email, country, city, address, district, Status, cardID, password)

            VALUES
            (@regNo, @regDate, @memberName, @dob, @Nationality, @Sex, @resPhone, @mobileNo1, @mobileNo2,
             @postBox, @Email, @country, @city, @address, @district, @Status, @cardID, @Password)";

                    SqlCommand cmd = new SqlCommand(insertQuery, con);

                    cmd.Parameters.AddWithValue("@regNo", newRegNo);
                    cmd.Parameters.AddWithValue("@regDate", DateTime.Now);
                    cmd.Parameters.AddWithValue("@Status", "Active");
                    cmd.Parameters.AddWithValue("@memberName", member.MemberName);
                    cmd.Parameters.AddWithValue("@dob", (object)member.Dob ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@Nationality", (object)member.Nationality ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@Sex", (object)member.Sex ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@resPhone", (object)member.ResPhone ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@mobileNo1", mobile);
                    cmd.Parameters.AddWithValue("@mobileNo2", member.MobileNo2 ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@postBox", member.PostBox ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@Email", member.Email ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@country", member.Country ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@city", member.City ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@address", member.Address ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@district", member.District ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@cardID", hardcodedCardId);
                    cmd.Parameters.AddWithValue("@Password", member.Password);

                    cmd.ExecuteNonQuery();

                    return Ok(new
                    {
                        status = "Success",
                        RegNo = newRegNo,
                        MemberName = member.MemberName,
                        CardID = hardcodedCardId,
                        Message = "Member registered successfully",
                        ResponseTime = DateTime.Now
                    });
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }
        }

        // 2️⃣ List all members with card details
        [HttpGet]
        [Route("api/members/list")]
        public IHttpActionResult GetMembers()
        {
            List<object> members = new List<object>();
            using (SqlConnection con = new SqlConnection(connString))
            {
                string query = @"SELECT p.regNo, p.memberName, p.email, p.mobileNo1, 
                                        p.cardID, l.cardType, l.cardDescription, p.Status
                                 FROM points_registration p
                                 LEFT JOIN loyalty_card_master l ON p.cardID = l.cardID";

                SqlCommand cmd = new SqlCommand(query, con);
                con.Open();
                SqlDataReader dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    members.Add(new
                    {
                        RegNo = dr["regNo"].ToString(),
                        MemberName = dr["memberName"].ToString(),
                        Email = dr["email"].ToString(),
                        MobileNo1 = dr["mobileNo1"].ToString(),
                        CardID = dr["cardID"].ToString(),
                        CardType = dr["cardType"].ToString(),
                        CardDescription = dr["cardDescription"].ToString(),
                        Status = dr["Status"].ToString(),
                        ResponseTime = DateTime.Now
                    });
                }
            }
            return Ok(members);
        }


        // 3️⃣ Get Member Details by MemberID
        [HttpGet]
        [Route("api/members/get/{input}")]
        public IHttpActionResult GetMemberByIdOrPhone(string input)
        {
            if (string.IsNullOrEmpty(input))
                return BadRequest("Member ID or Phone Number is required.");

            using (SqlConnection con = new SqlConnection(connString))
            {
                string query = @"
SELECT p.regNo, p.regDate, p.memberName, p.Nationality, p.Sex, p.resPhone,
       p.mobileNo1, p.mobileNo2, p.postBox, p.email, p.cardID, 
       p.Status,
       p.password,
       l.cardType, l.cardDescription
FROM points_registration p
LEFT JOIN loyalty_card_master l ON p.cardID = l.cardID
WHERE 
    p.regNo = @input
    OR p.mobileNo1 = @input
    OR p.mobileNo1 LIKE '%' + @input
    OR REPLACE(p.mobileNo1, '+', '') LIKE '%' + @input
    OR RIGHT(p.mobileNo1, LEN(@input)) = @input
    OR p.mobileNo2 = @input
    OR p.mobileNo2 LIKE '%' + @input
    OR REPLACE(p.mobileNo2, '+', '') LIKE '%' + @input
    OR RIGHT(p.mobileNo2, LEN(@input)) = @input
";

                SqlCommand cmd = new SqlCommand(query, con);
                cmd.Parameters.AddWithValue("@input", input);

                con.Open();
                SqlDataReader dr = cmd.ExecuteReader();

                if (!dr.Read())
                {
                    return Ok(new { Status = false, Message = "Member not found" });
                }

                var member = new
                {
                    Status = true,
                    RegNo = dr["regNo"].ToString(),
                    RegDate = dr["regDate"].ToString(),
                    MemberName = dr["memberName"].ToString(),
                    Nationality = dr["Nationality"].ToString(),
                    Sex = dr["Sex"].ToString(),
                    ResPhone = dr["resPhone"].ToString(),
                    MobileNo1 = dr["mobileNo1"].ToString(),
                    MobileNo2 = dr["mobileNo2"].ToString(),
                    PostBox = dr["postBox"].ToString(),
                    Email = dr["email"].ToString(),
                    CardID = dr["cardID"].ToString(),
                    CardType = dr["cardType"].ToString(),
                    CardDescription = dr["cardDescription"].ToString(),
                    StatusValue = dr["Status"].ToString(),
                    Password = dr["password"].ToString(),
                    ResponseTime = DateTime.Now
                };

                return Ok(member);
            }
        }

        [HttpPut]
        [Route("api/members/update/{regNo}")]
        public IHttpActionResult UpdateMember(string regNo, MemberModel member)
        {
            if (string.IsNullOrWhiteSpace(regNo))
                return BadRequest("Member ID is required.");

            using (SqlConnection con = new SqlConnection(connString))
            {
                try
                {
                    con.Open();

                    // ----------------------------
                    // Check if member exists
                    // ----------------------------
                    string checkQuery = "SELECT COUNT(*) FROM points_registration WHERE RegNo = @RegNo";

                    SqlCommand checkCmd = new SqlCommand(checkQuery, con);
                    checkCmd.Parameters.AddWithValue("@RegNo", regNo);

                    int exists = (int)checkCmd.ExecuteScalar();

                    if (exists == 0)
                        return NotFound();

                    // ----------------------------
                    // Name Validation
                    // ----------------------------
                    if (!string.IsNullOrWhiteSpace(member.MemberName))
                    {
                        if (!System.Text.RegularExpressions.Regex.IsMatch(member.MemberName, @"^[a-zA-Z\s]+$"))
                            return BadRequest("Member name should contain only letters.");
                    }

                    // ----------------------------
                    // DOB Validation
                    // ----------------------------
                    if (member.Dob != null && member.Dob > DateTime.Now)
                        return BadRequest("Date of birth cannot be in the future.");

                    // ----------------------------
                    // Email Validation
                    // ----------------------------
                    if (!string.IsNullOrWhiteSpace(member.Email))
                    {
                        if (!System.Text.RegularExpressions.Regex.IsMatch(member.Email,
                            @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                            return BadRequest("Invalid email format.");

                        // Check duplicate email
                        string emailQuery = @"
                SELECT COUNT(*) FROM points_registration 
                WHERE Email = @Email AND RegNo <> @RegNo";

                        SqlCommand emailCmd = new SqlCommand(emailQuery, con);
                        emailCmd.Parameters.AddWithValue("@Email", member.Email);
                        emailCmd.Parameters.AddWithValue("@RegNo", regNo);

                        int emailExists = (int)emailCmd.ExecuteScalar();

                        if (emailExists > 0)
                            return BadRequest("Email already used by another member.");
                    }

                    // ----------------------------
                    // Mobile Validation
                    // ----------------------------
                    if (!string.IsNullOrWhiteSpace(member.MobileNo1))
                    {
                        string mobile1 = member.MobileNo1.Trim().Replace(" ", "");

                        if (!System.Text.RegularExpressions.Regex.IsMatch(mobile1, @"^\d+$"))
                            return BadRequest("MobileNo1 must contain only digits.");

                        if (!System.Text.RegularExpressions.Regex.IsMatch(mobile1, @"^(96|97)\d{10}$"))
                            return BadRequest("MobileNo1 must be 12 digits and start with 96 or 97.");

                        member.MobileNo1 = mobile1;
                    }
                    // ----------------------------
                    // Duplicate Mobile Check
                    // ----------------------------
                    string mobileQuery = @"
SELECT COUNT(*)
FROM points_registration
WHERE RegNo <> @RegNo
AND MobileNo1 = @MobileNo1";

                    SqlCommand mobileCmd = new SqlCommand(mobileQuery, con);

                    mobileCmd.Parameters.AddWithValue("@MobileNo1",
    (object)member.MobileNo1 ?? DBNull.Value);

                    mobileCmd.Parameters.AddWithValue("@RegNo", regNo);

                    int mobileExists = (int)mobileCmd.ExecuteScalar();

                    if (mobileExists > 0)
                        return BadRequest("Mobile number already used by another member.");

                    // ----------------------------
                    // Password Validation
                    // ----------------------------
                    bool updatePassword = false;

                    if (!string.IsNullOrWhiteSpace(member.Password) ||
                        !string.IsNullOrWhiteSpace(member.ConfirmPassword))
                    {
                        if (member.Password != member.ConfirmPassword)
                            return BadRequest("Password and Confirm Password do not match.");

                        updatePassword = true;
                    }

                    // ----------------------------
                    // Update Query
                    // NOTE: RegNo is NOT changed here even if MobileNo1 changes,
                    // since RegNo is the URL/primary key for this record.
                    // If you want RegNo to always mirror MobileNo1, that requires
                    // updating every FK/reference to RegNo elsewhere (account_ledger,
                    // android_updation, etc.) and is a separate, bigger change.
                    // ----------------------------
                    string updateQuery = @"
            UPDATE points_registration
            SET 
                MemberName = @MemberName,
                DOB = @DOB,
                Nationality = @Nationality,
                Sex = @Sex,
                ResPhone = @ResPhone,
                MobileNo1 = @MobileNo1,
                MobileNo2 = @MobileNo2,
                PostBox = @PostBox,
                Email = @Email,
                Country = @Country,
                district = @district,
                City = @City,
                Address = @Address";

                    if (updatePassword)
                        updateQuery += ", Password = @Password";

                    updateQuery += " WHERE RegNo = @RegNo";

                    SqlCommand cmd = new SqlCommand(updateQuery, con);

                    cmd.Parameters.AddWithValue("@RegNo", regNo);
                    cmd.Parameters.AddWithValue("@MemberName", member.MemberName ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@DOB", (object)member.Dob ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@Nationality", member.Nationality ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@Sex", member.Sex ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@ResPhone", member.ResPhone ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@MobileNo1", member.MobileNo1 ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@MobileNo2", member.MobileNo2 ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@PostBox", member.PostBox ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@Email", member.Email ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@district", member.District ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@Country", member.Country ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@City", member.City ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@Address", member.Address ?? (object)DBNull.Value);

                    if (updatePassword)
                        cmd.Parameters.AddWithValue("@Password", member.Password);

                    int rows = cmd.ExecuteNonQuery();

                    if (rows > 0)
                    {
                        return Ok(new
                        {
                            Status = true,
                            Message = updatePassword ?
                                "Member details and password updated successfully" :
                                "Member details updated successfully",
                            RegNo = regNo,
                            MemberName = member.MemberName,
                            ResponseTime = DateTime.Now
                        });
                    }
                    else
                    {
                        return Ok(new { Status = false, Message = "No changes made" });
                    }
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }
        }


        [HttpPost]
        [Route("api/members/login")]
        public IHttpActionResult Login([FromBody] MemberModel member)
        {
            using (SqlConnection con = new SqlConnection(connString))
            {
                try
                {
                    string query = @"
SELECT regNo, memberName, cardID, Status
FROM points_registration
WHERE mobileNo1 = @mobileNo AND password = @password
";
                    SqlCommand cmd = new SqlCommand(query, con);
                    cmd.Parameters.AddWithValue("@mobileNo", member.MobileNo1?.Trim());
                    cmd.Parameters.AddWithValue("@password", member.Password?.Trim());

                    con.Open();
                    SqlDataReader reader = cmd.ExecuteReader();

                    if (reader.Read())
                    {
                        return Ok(new
                        {
                            status = "Success",
                            RegNo = reader["regNo"].ToString(),
                            MemberName = reader["memberName"].ToString(),
                            CardID = reader["cardID"].ToString(),
                            StatusText = reader["Status"].ToString(),
                            Message = "Login successful",
                            ResponseTime = DateTime.Now
                        });
                    }
                    else
                    {
                        return BadRequest("Invalid mobile number or password.");
                    }
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }
        }
        [HttpDelete]
        [Route("api/members/delete/{regNo}")]
        public IHttpActionResult DeleteMember(string regNo)
        {
            if (string.IsNullOrWhiteSpace(regNo))
                return BadRequest("Member ID (RegNo) is required.");

            using (SqlConnection con = new SqlConnection(connString))
            {
                SqlTransaction transaction = null;

                try
                {
                    con.Open();

                    // ============================================================
                    // START TRANSACTION
                    // ============================================================
                    transaction = con.BeginTransaction();

                    // ============================================================
                    // 1. CHECK MEMBER EXISTS
                    // ============================================================
                    string checkMemberQuery = @"
                SELECT COUNT(*)
                FROM points_registration
                WHERE RegNo = @RegNo";

                    using (SqlCommand checkCmd =
                           new SqlCommand(checkMemberQuery, con, transaction))
                    {
                        checkCmd.Parameters.AddWithValue("@RegNo", regNo);

                        int exists = Convert.ToInt32(checkCmd.ExecuteScalar());

                        if (exists == 0)
                        {
                            transaction.Rollback();

                            return NotFound();
                        }
                    }

                    // ============================================================
                    // 2. GET DELETE COUNTS
                    //    This is only for response information
                    // ============================================================

                    int voucherUsageCount = 0;
                    int voucherCount = 0;
                    int pointsCount = 0;

                    // ------------------------------------------------------------
                    // Voucher Usage Count
                    // ------------------------------------------------------------
                    string countUsageQuery = @"
                SELECT COUNT(*)
                FROM voucher_usage
                WHERE VoucherID IN
                (
                    SELECT coupenID
                    FROM trans_coupen
                    WHERE memberID = @RegNo
                )";

                    using (SqlCommand cmd =
                           new SqlCommand(countUsageQuery, con, transaction))
                    {
                        cmd.Parameters.AddWithValue("@RegNo", regNo);

                        voucherUsageCount =
                            Convert.ToInt32(cmd.ExecuteScalar());
                    }

                    // ------------------------------------------------------------
                    // Voucher Count
                    // ------------------------------------------------------------
                    string countVoucherQuery = @"
                SELECT COUNT(*)
                FROM trans_coupen
                WHERE memberID = @RegNo";

                    using (SqlCommand cmd =
                           new SqlCommand(countVoucherQuery, con, transaction))
                    {
                        cmd.Parameters.AddWithValue("@RegNo", regNo);

                        voucherCount =
                            Convert.ToInt32(cmd.ExecuteScalar());
                    }

                    // ------------------------------------------------------------
                    // Points Count
                    // ------------------------------------------------------------
                    string countPointsQuery = @"
                SELECT COUNT(*)
                FROM trans_points
                WHERE memberID = @RegNo";

                    using (SqlCommand cmd =
                           new SqlCommand(countPointsQuery, con, transaction))
                    {
                        cmd.Parameters.AddWithValue("@RegNo", regNo);

                        pointsCount =
                            Convert.ToInt32(cmd.ExecuteScalar());
                    }

                    // ============================================================
                    // 3. DELETE VOUCHER USAGE
                    // ============================================================
                    // voucher_usage depends on trans_coupen
                    // Therefore delete this FIRST.
                    // ============================================================

                    string deleteVoucherUsageQuery = @"
                DELETE FROM voucher_usage
                WHERE VoucherID IN
                (
                    SELECT coupenID
                    FROM trans_coupen
                    WHERE memberID = @RegNo
                )";

                    using (SqlCommand cmd =
                           new SqlCommand(deleteVoucherUsageQuery, con, transaction))
                    {
                        cmd.Parameters.AddWithValue("@RegNo", regNo);
                        cmd.ExecuteNonQuery();
                    }

                    // ============================================================
                    // 4. DELETE ALL VOUCHERS / COUPONS
                    // ============================================================
                    // This removes:
                    // - New vouchers
                    // - Completed vouchers
                    // - Redeemed vouchers
                    // - Voucher history
                    // ============================================================

                    string deleteCouponsQuery = @"
                DELETE FROM trans_coupen
                WHERE memberID = @RegNo";

                    using (SqlCommand cmd =
                           new SqlCommand(deleteCouponsQuery, con, transaction))
                    {
                        cmd.Parameters.AddWithValue("@RegNo", regNo);
                        cmd.ExecuteNonQuery();
                    }

                    // ============================================================
                    // 5. DELETE ALL POINT TRANSACTIONS
                    // ============================================================
                    // This removes all earned points/history for this member.
                    // ============================================================

                    string deletePointsQuery = @"
                DELETE FROM trans_points
                WHERE memberID = @RegNo";

                    using (SqlCommand cmd =
                           new SqlCommand(deletePointsQuery, con, transaction))
                    {
                        cmd.Parameters.AddWithValue("@RegNo", regNo);
                        cmd.ExecuteNonQuery();
                    }

                    // ============================================================
                    // 6. DELETE MEMBER ACCOUNT
                    // ============================================================

                    string deleteMemberQuery = @"
                DELETE FROM points_registration
                WHERE RegNo = @RegNo";

                    int memberRowsDeleted;

                    using (SqlCommand cmd =
                           new SqlCommand(deleteMemberQuery, con, transaction))
                    {
                        cmd.Parameters.AddWithValue("@RegNo", regNo);

                        memberRowsDeleted = cmd.ExecuteNonQuery();
                    }

                    // ============================================================
                    // 7. VERIFY MEMBER WAS DELETED
                    // ============================================================

                    if (memberRowsDeleted <= 0)
                    {
                        transaction.Rollback();

                        return Ok(new
                        {
                            Status = false,
                            Message = "Member deletion failed."
                        });
                    }

                    // ============================================================
                    // 8. COMMIT EVERYTHING
                    // ============================================================

                    transaction.Commit();

                    // ============================================================
                    // SUCCESS RESPONSE
                    // ============================================================

                    return Ok(new
                    {
                        Status = true,
                        Message = "Member account permanently deleted.",
                        RegNo = regNo,

                        DeletedData = new
                        {
                            MemberAccount = true,
                            PointsTransactions = pointsCount,
                            Vouchers = voucherCount,
                            VoucherUsageRecords = voucherUsageCount
                        },

                        ResponseTime = DateTime.Now
                    });
                }
                catch (Exception ex)
                {
                    // ============================================================
                    // ROLLBACK IF ANY ERROR OCCURS
                    // ============================================================

                    try
                    {
                        if (transaction != null)
                            transaction.Rollback();
                    }
                    catch
                    {
                        // Ignore rollback exception
                    }

                    return Ok(new
                    {
                        Status = false,
                        Message = "Account deletion failed. No data was deleted.",
                        Error = ex.Message,
                        RegNo = regNo
                    });
                }
            }
        }


    }
}