"""Authentication routes - JWT login, token refresh, password change."""
from datetime import datetime, timezone
from flask import Blueprint, request, jsonify
from flask_jwt_extended import (
    create_access_token, create_refresh_token,
    jwt_required, get_jwt_identity, get_jwt
)
from app.database import db
from app.models.user import User

auth_bp = Blueprint('auth', __name__)


@auth_bp.route('/login', methods=['POST'])
def login():
    """Authenticate user and return JWT tokens."""
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    username = data.get('username')
    password = data.get('password')
    
    if not username or not password:
        return jsonify({'error': 'Username and password are required'}), 400
    
    user = User.query.filter_by(username=username).first()
    if not user or not user.check_password(password):
        return jsonify({'error': 'Invalid username or password'}), 401
    
    if not user.is_active:
        return jsonify({'error': 'Account is disabled'}), 403
    
    # Update last login
    user.last_login_at = datetime.now(timezone.utc)
    db.session.commit()
    
    # Create tokens with user identity
    identity = str(user.id)
    additional_claims = {
        'username': user.username,
        'is_admin': user.is_admin,
    }
    
    access_token = create_access_token(identity=identity, additional_claims=additional_claims)
    refresh_token = create_refresh_token(identity=identity, additional_claims=additional_claims)
    
    return jsonify({
        'access_token': access_token,
        'refresh_token': refresh_token,
        'user': user.to_dict()
    }), 200


@auth_bp.route('/refresh', methods=['POST'])
@jwt_required(refresh=True)
def refresh():
    """Refresh access token using refresh token."""
    identity = get_jwt_identity()
    claims = get_jwt()
    
    user = User.query.get(int(identity))
    if not user or not user.is_active:
        return jsonify({'error': 'User not found or disabled'}), 403
    
    additional_claims = {
        'username': user.username,
        'is_admin': user.is_admin,
    }
    
    access_token = create_access_token(identity=identity, additional_claims=additional_claims)
    return jsonify({'access_token': access_token}), 200


@auth_bp.route('/me', methods=['GET'])
@jwt_required()
def get_current_user():
    """Get current authenticated user info."""
    user_id = int(get_jwt_identity())
    user = User.query.get(user_id)
    if not user:
        return jsonify({'error': 'User not found'}), 404
    return jsonify({'user': user.to_dict()}), 200


@auth_bp.route('/change-password', methods=['POST'])
@jwt_required()
def change_password():
    """Change current user's password."""
    user_id = int(get_jwt_identity())
    user = User.query.get(user_id)
    if not user:
        return jsonify({'error': 'User not found'}), 404
    
    data = request.get_json()
    current_password = data.get('current_password')
    new_password = data.get('new_password')
    
    if not current_password or not new_password:
        return jsonify({'error': 'Current and new password are required'}), 400
    
    if not user.check_password(current_password):
        return jsonify({'error': 'Current password is incorrect'}), 401
    
    if len(new_password) < 6:
        return jsonify({'error': 'New password must be at least 6 characters'}), 400
    
    user.set_password(new_password)
    db.session.commit()
    
    return jsonify({'message': 'Password changed successfully'}), 200


@auth_bp.route('/test-connection', methods=['GET', 'POST'])
def test_connection():
    """Test API connectivity.
    
    GET: Basic connectivity check (no auth required).
    POST with {username, password}: Also validates credentials.
    """
    result = {
        'status': 'ok',
        'message': 'WinWork API is running',
        'version': '1.0.0'
    }
    
    if request.method == 'POST':
        data = request.get_json()
        if data and data.get('username') and data.get('password'):
            from app.models.user import User
            user = User.query.filter_by(username=data['username'], is_active=True).first()
            if user and user.check_password(data['password']):
                result['authenticated'] = True
            else:
                result['authenticated'] = False
    
    return jsonify(result), 200
